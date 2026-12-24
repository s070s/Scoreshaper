using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Writes the per-note MIDI values (<see cref="NotePerformances"/>) into the MIDI that alphaTab generated, so a MIDI save
/// and every drag (they all go through MidiWriter) holds them exactly. alphaTab's generator cannot be told about them, so
/// each valued note is found in the generated events (same track, same key, nearest to where the note starts in each
/// bar it is played, so a repeat gives every pass the values) and its events are changed:
/// velocity = the note-on and note-off velocity; offset = the whole note moves by it; length = the note-off comes this long
/// after the note-on; wheel = pitch-bend events over the note, along the straight line between its points (centre again just before its end); keyswitch = a short
/// note-on/off of that key just before the note, on the note's channel. A note played in strokes (tremolo picking, trill, <see cref="NoteStrokes"/>) is one note here: all
/// its strokes get the velocity and move by the offset, and the length cuts or ends the last one. All notes of a track share one channel and so one wheel: when a newer bent note
/// starts, the older note's wheel events from that tick on are left out, so the newest bent note has the wheel (FR-O13).
/// A song without values is not touched at all (same bytes as before).
/// </summary>
internal static class NotePerformanceMidi
{
    // The keyswitch starts the track's lead time before the note (KeyswitchMaps, 11 ticks unless the track's map says otherwise) and ends one tick before it.
    private const int KeyswitchVelocity = 100;
    private const int WheelCentre = 8192;

    // The line between two curve points is written as small steps, so the pitch glides: at most one every 10 ticks, and none finer than 32 wheel positions.
    private const int TicksPerWheelStep = 10;
    private const int PositionsPerWheelStep = 32;

    // Order of events that share a tick: a note-off first (a repeated key must end before it starts again), a note-on last.
    private const int NoteOffRank = 0;
    private const int OtherRank = 1;
    private const int NoteOnRank = 2;

    private sealed record Pair(NoteOnEvent On, NoteOffEvent? Off);

    /// <summary>One valued note as it is played once: its note events (more than one when it is played in strokes), the first one first.</summary>
    private sealed record Match(List<Pair> Strokes, NotePerformance Values, int LeadTicks);

    /// <summary>The wheel events of one bent note: the channel they are on, where the note starts, and the events in time order.</summary>
    private sealed record WheelRun(double Channel, double Start, List<PitchBendEvent> Events);

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift)
    {
        var valued = ScoreFacts.AllNotes(score).Where(NotePerformances.Has).ToList();
        if (valued.Count == 0)
        {
            return;
        }

        var claimed = new HashSet<MidiEvent>();
        var indexes = new Dictionary<int, TrackIndex>();
        var matches = new List<Match>();
        foreach (var note in valued)
        {
            matches.AddRange(FindEvents(note, midiFile, lookup, tickShift, indexes, claimed));
        }

        foreach (var track in matches.GroupBy(match => (int)match.Strokes[0].On.Track))
        {
            ChangeTrack(midiFile.Tracks[track.Key], track.ToList());
        }
    }

    /// <summary>The note-ons (and their note-offs) of the note in each bar pass; none for a note that makes no sound (a tied note).</summary>
    private static List<Match> FindEvents(Note note, MidiFile midiFile, MidiTickLookup lookup, double tickShift, Dictionary<int, TrackIndex> indexes, HashSet<MidiEvent> claimed)
    {
        var found = new List<Match>();
        int trackIndex = (int)note.Beat.Voice.Bar.Staff.Track.Index;
        if (trackIndex >= midiFile.Tracks.Count)
        {
            return found;
        }

        if (!indexes.TryGetValue(trackIndex, out var index))
        {
            index = new TrackIndex(midiFile.Tracks[trackIndex]);
            indexes[trackIndex] = index;
        }

        double window = Math.Max(note.Beat.PlaybackDuration, 1);
        var candidates = index.OnByKey.GetValueOrDefault(KeyOf(note)) ?? [];
        var values = NotePerformances.Get(note)!;
        foreach (var pass in lookup.MasterBars.Where(pass => pass.MasterBar == note.Beat.Voice.Bar.MasterBar))
        {
            double expected = pass.Start + note.Beat.PlaybackStart + tickShift;
            var on = Nearest(candidates, expected, window, claimed);
            if (on is null)
            {
                continue;
            }

            var strokes = new List<Pair> { Claim(on, index, claimed) };
            double end = expected + note.Beat.PlaybackDuration + PlainHeldPartSlack(note);
            var later = NoteStrokes.After(note, on, index.AllOn, end, claimed);
            strokes.AddRange(later.Select(stroke => Claim(stroke, index, claimed)));
            found.Add(new Match(strokes, values, KeyswitchMaps.LeadTicksOf(note.Beat.Voice.Bar.Staff.Track)));
        }

        return found;
    }

    /// <summary>The MIDI key alphaTab writes for the note: for a drum its sound number, not its place in the track's drum list.</summary>
    internal static double KeyOf(Note note) => note.IsPercussion ? MusicReader.SoundingPitch(note) : note.CalculateRealValue(true, true);

    /// <summary>
    /// A trill that ends on its second note strikes the written note once more where a plain held part begins (<see cref="NoteStrokes.StopAtTies"/>), so that one
    /// belongs to the trilled note too.
    /// </summary>
    private static double PlainHeldPartSlack(Note note) =>
        note.TieDestination is { } held && !NoteStrokes.IsPlayedInStrokes(held) ? 1 : 0;

    /// <summary>The note-on with its note-off (the first free one after it), both taken for this note.</summary>
    private static Pair Claim(NoteOnEvent on, TrackIndex index, HashSet<MidiEvent> claimed)
    {
        var offs = index.OffByChannelKey.GetValueOrDefault((on.Channel, on.NoteKey)) ?? [];
        // Strictly after: a note-off at the same tick ends the note before.
        var off = offs.Skip(FirstAtOrAfter(offs, on.Tick + 1)).FirstOrDefault(candidate => !claimed.Contains(candidate));
        claimed.Add(on);
        if (off is not null)
        {
            claimed.Add(off);
        }

        return new Pair(on, off);
    }

    /// <summary>The unclaimed note-on closest to the expected tick, within the window; the list is in time order.</summary>
    internal static NoteOnEvent? Nearest(List<NoteOnEvent> candidates, double expected, double window, HashSet<MidiEvent> claimed)
    {
        NoteOnEvent? nearest = null;
        for (int position = FirstAtOrAfter(candidates, expected - window); position < candidates.Count && candidates[position].Tick <= expected + window; position++)
        {
            var candidate = candidates[position];
            bool isCloser = nearest is null || Math.Abs(candidate.Tick - expected) < Math.Abs(nearest.Tick - expected);
            if (!claimed.Contains(candidate) && isCloser)
            {
                nearest = candidate;
            }
        }

        return nearest;
    }

    /// <summary>The position of the first event at or after the tick in a list in time order (binary search).</summary>
    internal static int FirstAtOrAfter<T>(List<T> events, double tick)
        where T : MidiEvent
    {
        int low = 0;
        int high = events.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (events[middle].Tick < tick)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>One track's note events by key, in time order, so each valued note is found without scanning the whole track.</summary>
    internal sealed class TrackIndex
    {
        public TrackIndex(MidiTrack track)
        {
            AllOn = [.. track.Events.OfType<NoteOnEvent>()];
            OnByKey = AllOn.GroupBy(midiEvent => midiEvent.NoteKey).ToDictionary(group => group.Key, group => group.ToList());
            OffByChannelKey = track.Events.OfType<NoteOffEvent>().GroupBy(midiEvent => (midiEvent.Channel, midiEvent.NoteKey)).ToDictionary(group => group.Key, group => group.ToList());
        }

        public List<NoteOnEvent> AllOn { get; }

        public Dictionary<double, List<NoteOnEvent>> OnByKey { get; }

        public Dictionary<(double Channel, double Key), List<NoteOffEvent>> OffByChannelKey { get; }
    }

    /// <summary>Changes the matched notes and puts every event of the track back in time order (one pass, so a whole song stays fast).</summary>
    private static void ChangeTrack(MidiTrack track, List<Match> matches)
    {
        var added = new List<MidiEvent>();
        var removed = new HashSet<MidiEvent>();
        var wheelRuns = new List<WheelRun>();
        foreach (var match in matches)
        {
            Change(match, added, removed, wheelRuns);
        }

        added.AddRange(NewestWheelOnly(wheelRuns));
        Rewrite(track, track.Events.Where(midiEvent => !removed.Contains(midiEvent)).Concat(added));
    }

    /// <summary>Gives the track these events, in time order.</summary>
    internal static void Rewrite(MidiTrack track, IEnumerable<MidiEvent> events)
    {
        var all = events.ToList();
        var sorted = all.OrderBy(midiEvent => midiEvent.Tick).ThenBy(Rank).ToList();
        track.Events.Clear();
        foreach (var midiEvent in sorted)
        {
            track.Events.Add(midiEvent);
        }
    }

    private static int Rank(MidiEvent midiEvent) => midiEvent switch
    {
        NoteOffEvent => NoteOffRank,
        NoteOnEvent => NoteOnRank,
        _ => OtherRank,
    };

    /// <summary>The wheel events that stay: those of a note that start before the next bent note of its channel starts (the newest bent note takes the wheel).</summary>
    private static IEnumerable<PitchBendEvent> NewestWheelOnly(List<WheelRun> wheelRuns)
    {
        foreach (var channelRuns in wheelRuns.GroupBy(run => run.Channel))
        {
            var inOrder = channelRuns.OrderBy(run => run.Start).ToList();
            for (int index = 0; index < inOrder.Count; index++)
            {
                double cutoff = index + 1 < inOrder.Count ? inOrder[index + 1].Start : double.MaxValue;
                foreach (var midiEvent in inOrder[index].Events.Where(midiEvent => midiEvent.Tick < cutoff))
                {
                    yield return midiEvent;
                }
            }
        }
    }

    private static void Change(Match match, List<MidiEvent> added, HashSet<MidiEvent> removed, List<WheelRun> wheelRuns)
    {
        var (strokes, values, leadTicks) = match;
        var on = strokes[0].On;
        double oldStart = on.Tick;
        double start = Math.Max(0, oldStart + values.OffsetTicks);
        foreach (var (strokeOn, strokeOff) in strokes)
        {
            if (values.Velocity is { } velocity)
            {
                strokeOn.NoteVelocity = velocity;
                if (strokeOff is not null)
                {
                    strokeOff.NoteVelocity = velocity;
                }
            }

            strokeOn.Tick += start - oldStart;
            if (strokeOff is not null)
            {
                strokeOff.Tick += start - oldStart;
            }
        }

        var last = strokes[^1];
        if (values.LengthTicks is { } length)
        {
            // The strokes that would start after the sound has ended go; the one that is left last ends with it.
            var late = strokes.Where(stroke => stroke.On.Tick >= start + length).ToList();
            removed.UnionWith(late.SelectMany(stroke => new MidiEvent?[] { stroke.On, stroke.Off }).OfType<MidiEvent>());
            last = strokes[strokes.Count - late.Count - 1];
            if (last.Off is not null)
            {
                last.Off.Tick = start + length;
            }
        }

        double end = values.LengthTicks is { } sound ? start + sound : last.Off?.Tick ?? start;
        AddWheel(match, start, end, wheelRuns);
        if (values.Keyswitch is { } keyswitch)
        {
            double keyswitchOff = Math.Max(start - 1, 0);
            double keyswitchOn = Math.Max(start - leadTicks, 0);
            added.Add(new NoteOnEvent(on.Track, keyswitchOn, on.Channel, keyswitch, KeyswitchVelocity));
            added.Add(new NoteOffEvent(on.Track, keyswitchOff, on.Channel, keyswitch, KeyswitchVelocity));
        }
    }

    private static void AddWheel(Match match, double start, double end, List<WheelRun> wheelRuns)
    {
        var points = match.Values.Wheel;
        if (points.Count == 0)
        {
            return;
        }

        var events = AlongTheLine(points).Select(point => new PitchBendEvent(match.Strokes[0].On.Track, start + point.Tick, match.Strokes[0].On.Channel, point.Value + WheelCentre)).ToList();

        // The wheel belongs to the channel, so it goes back to the centre before the next note on that channel.
        double reset = Math.Max(end - 1, start + points[^1].Tick);
        events.Add(new PitchBendEvent(match.Strokes[0].On.Track, reset, match.Strokes[0].On.Channel, WheelCentre));
        wheelRuns.Add(new WheelRun(match.Strokes[0].On.Channel, start, events));
    }

    /// <summary>The curve's points with the steps between them. A MIDI wheel holds its position until the next event, so points without steps are jumps.</summary>
    private static IEnumerable<PitchWheelPoint> AlongTheLine(IReadOnlyList<PitchWheelPoint> points)
    {
        for (int index = 0; index < points.Count; index++)
        {
            yield return points[index];
            if (index + 1 < points.Count)
            {
                foreach (var between in StepsBetween(points, points[index], points[index + 1]))
                {
                    yield return between;
                }
            }
        }
    }

    /// <summary>The steps inside one piece of the line, none for points close together (a tick apart stays a jump, so a square keeps its shape).</summary>
    private static IEnumerable<PitchWheelPoint> StepsBetween(IReadOnlyList<PitchWheelPoint> points, PitchWheelPoint from, PitchWheelPoint to)
    {
        int ticks = to.Tick - from.Tick;
        int steps = Math.Min(ticks / TicksPerWheelStep, Math.Abs(to.Value - from.Value) / PositionsPerWheelStep);
        for (int step = 1; step < steps; step++)
        {
            int tick = from.Tick + (int)((long)ticks * step / steps);
            yield return new PitchWheelPoint(tick, RollCurves.ValueAt(points, tick));
        }
    }
}
