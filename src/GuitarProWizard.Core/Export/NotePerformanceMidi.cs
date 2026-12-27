using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;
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
/// its strokes get the velocity and move by the offset, and the length cuts or ends the last one. A note-off ends every sounding note of its key, so a note
/// that the values moved over a later note of the same key ends where that one starts, unless the two sounded together before (<see cref="EndBeforeRepeats"/>). All notes of a track share one channel and so one wheel: when a newer bent note
/// starts, the older note's wheel events from that tick on are left out, so the newest bent note has the wheel (FR-O13). The exact curve also wins over the
/// wheel events alphaTab made for the same note (a Guitar Pro bend, a whammy bar, a vibrato mark, a slide): those are taken out; only a slide under a vibrato curve stays.
/// The wheel events that stay move with their note (<see cref="NoteWheelShift"/>).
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

    // Order of events that share a tick: a note-off first (a repeated key must end before it starts again), a note-on last,
    // and of the note-ons a keyswitch before the notes it is for.
    private const int NoteOffRank = 0;
    private const int OtherRank = 1;
    private const int KeyswitchOnRank = 2;
    private const int NoteOnRank = 3;

    private sealed record Pair(NoteOnEvent On, NoteOffEvent? Off);

    /// <summary>One valued note as it is played once: where its beat is written and its note events (more than one when it is played in strokes), the first one first.</summary>
    private sealed record Match(Note Note, double BeatStart, List<Pair> Strokes, NotePerformance Values, int LeadTicks);

    /// <summary>The wheel events of one bent note: the channel they are on, where the note starts, and the events in time order.</summary>
    private sealed record WheelRun(double Channel, double Start, List<PitchBendEvent> Events);

    /// <summary>A note of the track with where it sounded before the values moved it, and whether it is one of the valued ones.</summary>
    private sealed class Sounding(Pair pair, NoteOffEvent off, bool isValued)
    {
        public NoteOnEvent On { get; } = pair.On;

        public NoteOffEvent Off { get; } = off;

        public double OldStart { get; } = pair.On.Tick;

        private double OldEnd { get; } = off.Tick;

        public bool IsValued { get; } = isValued;

        public bool SoundedWith(Sounding other) => OldStart < other.OldEnd && other.OldStart < OldEnd;
    }

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift, PairedNotesHandler handler)
    {
        var pairs = handler.Pairs;
        // A note without a sound of its own must not take the note-on of a neighbour.
        var valued = ScoreFacts.AllNotes(score).Where(note => NotePerformances.Has(note) && NoteEvents.HasOwnStart(note)).ToList();
        if (valued.Count == 0)
        {
            return;
        }

        var claimed = new HashSet<MidiEvent>();
        var indexes = new Dictionary<int, TrackIndex>();
        var matches = new List<Match>();
        var passes = new PlayedPasses(lookup);
        foreach (var note in valued)
        {
            matches.AddRange(FindEvents(note, midiFile, passes, tickShift, indexes, claimed, pairs));
        }

        foreach (var track in matches.GroupBy(match => (int)match.Strokes[0].On.Track))
        {
            ChangeTrack(midiFile.Tracks[track.Key], track.ToList(), indexes[track.Key], handler);
        }
    }

    /// <summary>The note-ons (and their note-offs) of the note in each bar pass.</summary>
    private static List<Match> FindEvents(Note note, MidiFile midiFile, PlayedPasses passes, double tickShift, Dictionary<int, TrackIndex> indexes, HashSet<MidiEvent> claimed,
        Dictionary<NoteOnEvent, NoteOffEvent> pairs)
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
        foreach (var pass in passes.Of(note.Beat.Voice.Bar))
        {
            double expected = pass.Start + OpeningGraces.HeardStart(note.Beat, pass.Start) + tickShift;
            // Of two note-ons at the same place, the one as long as the note's beat is its own.
            var on = Nearest(candidates, expected, window, claimed, candidate => pairs.TryGetValue(candidate, out var off) && off.Tick - candidate.Tick == note.Beat.PlaybackDuration);
            if (on is null)
            {
                continue;
            }

            var strokes = new List<Pair> { Claim(on, index, claimed, pairs) };
            double end = expected + GraceSwing.HeardLength(note.Beat) + PlainHeldPartSlack(note);
            var later = NoteStrokes.After(note, on, index.AllOn, end, claimed);
            strokes.AddRange(later.Select(stroke => Claim(stroke, index, claimed, pairs)));
            found.Add(new Match(note, expected, strokes, values, KeyswitchMaps.LeadTicksOf(note.Beat.Voice.Bar.Staff.Track)));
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

    /// <summary>The note-on with its own note-off, both taken for this note.</summary>
    private static Pair Claim(NoteOnEvent on, TrackIndex index, HashSet<MidiEvent> claimed, Dictionary<NoteOnEvent, NoteOffEvent> pairs)
    {
        bool hasOwn = pairs.TryGetValue(on, out var own) && index.AllOff.Contains(own) && !claimed.Contains(own);
        var off = hasOwn ? own : FirstFreeOff(on, index, claimed);
        claimed.Add(on);
        if (off is not null)
        {
            claimed.Add(off);
        }

        return new Pair(on, off);
    }

    // For a note-on whose note-off a later step took away: the first free one after it (strictly after: one at the same tick ends the note before).
    private static NoteOffEvent? FirstFreeOff(NoteOnEvent on, TrackIndex index, HashSet<MidiEvent> claimed)
    {
        var offs = index.OffByChannelKey.GetValueOrDefault((on.Channel, on.NoteKey)) ?? [];
        return offs.Skip(FirstAtOrAfter(offs, on.Tick + 1)).FirstOrDefault(candidate => !claimed.Contains(candidate));
    }

    /// <summary>The unclaimed note-on closest to the expected tick, within the window; the list is in time order.</summary>
    internal static NoteOnEvent? Nearest(List<NoteOnEvent> candidates, double expected, double window, HashSet<MidiEvent> claimed, Func<NoteOnEvent, bool>? isPreferred = null)
    {
        NoteOnEvent? nearest = null;
        for (int position = FirstAtOrAfter(candidates, expected - window); position < candidates.Count && candidates[position].Tick <= expected + window; position++)
        {
            var candidate = candidates[position];
            bool isCloser = nearest is null || Math.Abs(candidate.Tick - expected) < Math.Abs(nearest.Tick - expected)
                || (candidate.Tick == nearest.Tick && isPreferred is not null && isPreferred(candidate) && !isPreferred(nearest));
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
            AllOff = [.. track.Events.OfType<NoteOffEvent>()];
            OffByChannelKey = AllOff.GroupBy(midiEvent => (midiEvent.Channel, midiEvent.NoteKey)).ToDictionary(group => group.Key, group => group.ToList());
            WheelByChannel = track.Events.OfType<PitchBendEvent>().GroupBy(midiEvent => midiEvent.Channel).ToDictionary(group => group.Key, group => group.ToList());
        }

        public List<NoteOnEvent> AllOn { get; }

        public HashSet<NoteOffEvent> AllOff { get; }

        public Dictionary<double, List<NoteOnEvent>> OnByKey { get; }

        public Dictionary<(double Channel, double Key), List<NoteOffEvent>> OffByChannelKey { get; }

        public Dictionary<double, List<PitchBendEvent>> WheelByChannel { get; }
    }

    /// <summary>Changes the matched notes and puts every event of the track back in time order (one pass, so a whole song stays fast).</summary>
    private static void ChangeTrack(MidiTrack track, List<Match> matches, TrackIndex index, PairedNotesHandler handler)
    {
        var pairs = handler.Pairs;
        var added = new List<MidiEvent>();
        var removed = new HashSet<MidiEvent>();
        var wheelRuns = new List<WheelRun>();
        var sounding = SoundingNotes(matches, index, pairs);
        // Before the notes move: alphaTab made its wheel events where the notes are now.
        removed.UnionWith(matches.Where(match => match.Values.Wheel.Count > 0).SelectMany(match => ReplacedWheel(match, index)));
        var moved = matches.Select(match => new NoteWheelShift.MovedNote(match.Note.Beat, match.BeatStart, match.Strokes[0].On, match.Values.OffsetTicks)).ToList();
        NoteWheelShift.Apply(moved, index, handler, removed);
        foreach (var match in matches)
        {
            Change(match, removed);
        }

        EndBeforeRepeats(sounding.Where(note => !removed.Contains(note.On)));
        // After the ends are final: the wheel goes back to the centre just before the end.
        foreach (var match in matches)
        {
            AddWheelRun(match, removed, wheelRuns);
        }

        AddKeyswitches(matches, added);
        var keyswitchOns = added.OfType<NoteOnEvent>().Cast<MidiEvent>().ToHashSet();
        added.AddRange(NewestWheelOnly(wheelRuns));
        Rewrite(track, track.Events.Where(midiEvent => !removed.Contains(midiEvent)).Concat(added), keyswitchOns);
    }

    /// <summary>Gives the track these events, in time order.</summary>
    internal static void Rewrite(MidiTrack track, IEnumerable<MidiEvent> events, IReadOnlySet<MidiEvent>? keyswitchOns = null)
    {
        var all = events.ToList();
        var sorted = all.OrderBy(midiEvent => midiEvent.Tick)
            .ThenBy(midiEvent => keyswitchOns?.Contains(midiEvent) == true ? KeyswitchOnRank : Rank(midiEvent)).ToList();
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

    /// <summary>Every note of the track that has both its events, as it sounds before the values are applied.</summary>
    private static List<Sounding> SoundingNotes(List<Match> matches, TrackIndex index, Dictionary<NoteOnEvent, NoteOffEvent> pairs)
    {
        var valued = matches.SelectMany(match => match.Strokes).ToList();
        var notes = valued.Where(pair => pair.Off is not null).Select(pair => new Sounding(pair, pair.Off!, true)).ToList();
        var taken = valued.SelectMany(pair => new MidiEvent?[] { pair.On, pair.Off }).OfType<MidiEvent>().ToHashSet();
        foreach (var on in index.AllOn.Where(on => !taken.Contains(on)))
        {
            if (pairs.TryGetValue(on, out var off) && index.AllOff.Contains(off) && !taken.Contains(off))
            {
                notes.Add(new Sounding(new Pair(on, off), off, false));
            }
        }

        return notes;
    }

    /// <summary>
    /// Ends a note where a later note of its channel and key starts, when one of the two has values and they did not sound together before: its
    /// note-off would end the later note too. Two that start on one tick now end together.
    /// </summary>
    private static void EndBeforeRepeats(IEnumerable<Sounding> notes)
    {
        foreach (var sameKey in notes.GroupBy(note => (note.On.Channel, note.On.NoteKey)))
        {
            var inOrder = sameKey.OrderBy(note => note.On.Tick).ThenBy(note => note.OldStart).ToList();
            // Last first, so a note that ends together with a later one takes that one's final end.
            for (int position = inOrder.Count - 2; position >= 0; position--)
            {
                EndBeforeNext(inOrder, position);
            }
        }
    }

    private static void EndBeforeNext(List<Sounding> inOrder, int position)
    {
        var note = inOrder[position];
        for (int later = position + 1; later < inOrder.Count && inOrder[later].On.Tick < note.Off.Tick; later++)
        {
            var next = inOrder[later];
            if ((note.IsValued || next.IsValued) && !note.SoundedWith(next))
            {
                // Never at its own start: its note-off would come first and it would stay on for ever.
                note.Off.Tick = next.On.Tick > note.On.Tick ? next.On.Tick : next.Off.Tick;
                return;
            }
        }
    }

    /// <summary>Gives the note's events the velocity and moves them; the length sets where the last stroke ends.</summary>
    private static void Change(Match match, HashSet<MidiEvent> removed)
    {
        var (_, _, strokes, values, _) = match;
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
    }

    /// <summary>The wheel events of the changed note.</summary>
    private static void AddWheelRun(Match match, HashSet<MidiEvent> removed, List<WheelRun> wheelRuns)
    {
        var strokes = match.Strokes;
        double start = strokes[0].On.Tick;
        var last = strokes.LastOrDefault(stroke => !removed.Contains(stroke.On)) ?? strokes[0];
        double end = last.Off?.Tick ?? start + (match.Values.LengthTicks ?? 0);
        // Without a note-off the end is a guess, and then every point must stay.
        AddWheel(match, start, end, last.Off is not null, wheelRuns);
    }

    /// <summary>
    /// The switch belongs to the moment of a chord, not to each of its notes: each key is written once for a beat (in each pass through its bar) and a
    /// channel, before the earliest note that asks for it.
    /// </summary>
    private static void AddKeyswitches(List<Match> matches, List<MidiEvent> added)
    {
        var moments = matches.Where(match => match.Values.Keyswitch is not null)
            .GroupBy(match => (match.Note.Beat, match.BeatStart, match.Strokes[0].On.Channel, match.Values.Keyswitch));
        foreach (var moment in moments)
        {
            var earliest = moment.MinBy(match => match.Strokes[0].On.Tick)!;
            var on = earliest.Strokes[0].On;
            double keyswitchOn = Math.Max(on.Tick - earliest.LeadTicks, 0);
            // On the very first note there is no time before it: the key still ends after it starts.
            double keyswitchOff = Math.Max(on.Tick - 1, keyswitchOn + 1);
            int keyswitch = earliest.Values.Keyswitch!.Value;
            added.Add(new NoteOnEvent(on.Track, keyswitchOn, on.Channel, keyswitch, KeyswitchVelocity));
            added.Add(new NoteOffEvent(on.Track, keyswitchOff, on.Channel, keyswitch, KeyswitchVelocity));
        }
    }

    private static void AddWheel(Match match, double start, double end, bool isEndKnown, List<WheelRun> wheelRuns)
    {
        var points = match.Values.Wheel;
        if (points.Count == 0)
        {
            return;
        }

        double slideOutStart = SlideOutStartUnderVibrato(match, start);
        double slideInEnd = SlideInEndUnderVibrato(match, start);
        // A curve longer than its note would bend the next note of the channel.
        double latest = isEndKnown ? end : double.MaxValue;
        var events = AlongTheLine(points)
            .Where(point => start + point.Tick < slideOutStart && start + point.Tick >= slideInEnd && start + point.Tick <= latest)
            .Select(point => new PitchBendEvent(match.Strokes[0].On.Track, start + point.Tick, match.Strokes[0].On.Channel, point.Value + WheelCentre)).ToList();

        // The wheel belongs to the channel, so it goes back to the centre before the next note on that channel; never inside a legato slide, whose
        // target is not struck again.
        double reset = Math.Max(end - 1, Math.Min(start + points[^1].Tick, latest));
        bool isInLegatoSlide = match.Note.SlideOutType == SlideOutType.Legato && slideOutStart < double.MaxValue && end <= start + match.Note.Beat.PlaybackDuration;
        if (!isInLegatoSlide)
        {
            events.Add(new PitchBendEvent(match.Strokes[0].On.Track, reset, match.Strokes[0].On.Channel, WheelCentre));
        }

        wheelRuns.Add(new WheelRun(match.Strokes[0].On.Channel, start, events));
    }

    /// <summary>The wheel events alphaTab made on the note's channel while it sounds, which its exact curve replaces.</summary>
    private static List<PitchBendEvent> ReplacedWheel(Match match, TrackIndex index)
    {
        var on = match.Strokes[0].On;
        double start = on.Tick;
        double end = match.Strokes.Max(stroke => stroke.Off?.Tick ?? start);
        var wheel = index.WheelByChannel.GetValueOrDefault(on.Channel) ?? [];
        // A note of the channel that starts after this note's own beat (a tie or let ring still sounding) has wheel events of its own.
        double beatEnd = start + match.Note.Beat.PlaybackDuration;
        var newer = index.AllOn.Skip(FirstAtOrAfter(index.AllOn, beatEnd)).FirstOrDefault(other => other.Channel == on.Channel && other.Tick <= end);
        double last = newer?.Tick ?? end;
        var replaced = wheel.Skip(FirstAtOrAfter(wheel, start)).TakeWhile(midiEvent => midiEvent.Tick <= last).ToList();
        if (newer is not null && replaced.Any(midiEvent => midiEvent.Tick == newer.Tick))
        {
            // Where the two meet, the last event is the newer note's.
            replaced.RemoveAt(replaced.Count - 1);
        }

        // The centre that every note starts from stays.
        int startsAtCentre = replaced.FindIndex(midiEvent => midiEvent.Tick == start && midiEvent.Value == WheelCentre);
        if (startsAtCentre >= 0)
        {
            replaced.RemoveAt(startsAtCentre);
        }

        double slideOutStart = SlideOutStartUnderVibrato(match, start);
        double slideInEnd = SlideInEndUnderVibrato(match, start);
        return [.. replaced.Where(midiEvent => midiEvent.Tick < slideOutStart && midiEvent.Tick >= slideInEnd)];
    }

    /// <summary>Where the slide out of a note with a vibrato curve takes the wheel over; never for a note without both.</summary>
    private static double SlideOutStartUnderVibrato(Match match, double start)
    {
        var slide = match.Note.SlideOutType;
        if (slide == SlideOutType.None || RollCurves.KindOf(match.Values.Wheel) != RollCurveKind.Vibrato)
        {
            return double.MaxValue;
        }

        var settings = ScoreReader.CreateAlphaTabSettings().Player.Slide;
        bool isToNextNote = slide is SlideOutType.Shift or SlideOutType.Legato;
        double share = isToNextNote ? settings.ShiftSlideDurationRatio : settings.SimpleSlideDurationRatio;
        return start + (match.Note.Beat.PlaybackDuration * (1 - share));
    }

    /// <summary>Until where the slide into a note with a vibrato curve has the wheel; 0 when it has none.</summary>
    private static double SlideInEndUnderVibrato(Match match, double start)
    {
        if (match.Note.SlideInType == SlideInType.None || RollCurves.KindOf(match.Values.Wheel) != RollCurveKind.Vibrato)
        {
            return 0;
        }

        var settings = ScoreReader.CreateAlphaTabSettings().Player.Slide;
        return start + (match.Note.Beat.PlaybackDuration * settings.SimpleSlideDurationRatio);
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
