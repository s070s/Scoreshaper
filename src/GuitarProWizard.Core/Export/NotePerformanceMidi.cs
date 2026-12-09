using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Writes the per-note MIDI values (<see cref="NotePerformances"/>) into the MIDI that alphaTab generated, so a MIDI save
/// and every drag (they all go through MidiWriter) holds them exactly. alphaTab's generator cannot be told about them, so
/// each valued note is found in the generated events (same track, same key, nearest to where the note starts in each
/// bar it is played, so a repeat gives every pass the values) and its events are changed:
/// velocity = the note-on and note-off velocity; offset = the whole note moves by it; length = the note-off comes this long
/// after the note-on; wheel = pitch-bend events over the note (centre again just before its end); keyswitch = a short
/// note-on/off of that key just before the note, on the note's channel.
/// A song without values is not touched at all (same bytes as before).
/// </summary>
internal static class NotePerformanceMidi
{
    // The keyswitch sounds this long, ending one tick before the note.
    private const int KeyswitchTicks = 10;
    private const int KeyswitchVelocity = 100;
    private const int WheelCentre = 8192;

    // Order of events that share a tick: a note-off first (a repeated key must end before it starts again), a note-on last.
    private const int NoteOffRank = 0;
    private const int OtherRank = 1;
    private const int NoteOnRank = 2;

    private sealed record Match(NoteOnEvent On, NoteOffEvent? Off, NotePerformance Values);

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift)
    {
        var valued = ScoreFacts.AllNotes(score).Where(NotePerformances.Has).ToList();
        if (valued.Count == 0)
        {
            return;
        }

        var claimed = new HashSet<MidiEvent>();
        var matches = new List<Match>();
        foreach (var note in valued)
        {
            matches.AddRange(FindEvents(note, midiFile, lookup, tickShift, claimed));
        }

        foreach (var track in matches.GroupBy(match => (int)match.On.Track))
        {
            ChangeTrack(midiFile.Tracks[track.Key], track.ToList());
        }
    }

    /// <summary>The note-on (and its note-off) of the note in each bar pass; none for a note that makes no sound (a tied note).</summary>
    private static List<Match> FindEvents(Note note, MidiFile midiFile, MidiTickLookup lookup, double tickShift, HashSet<MidiEvent> claimed)
    {
        var found = new List<Match>();
        int trackIndex = (int)note.Beat.Voice.Bar.Staff.Track.Index;
        if (trackIndex >= midiFile.Tracks.Count)
        {
            return found;
        }

        var events = midiFile.Tracks[trackIndex].Events;
        double key = note.CalculateRealValue(true, true);
        double window = Math.Max(note.Beat.PlaybackDuration, 1);
        var values = NotePerformances.Get(note)!;
        foreach (var pass in lookup.MasterBars.Where(pass => pass.MasterBar == note.Beat.Voice.Bar.MasterBar))
        {
            double expected = pass.Start + note.Beat.PlaybackStart + tickShift;
            var on = events.OfType<NoteOnEvent>()
                .Where(candidate => !claimed.Contains(candidate) && (note.IsPercussion || candidate.NoteKey == key) && Math.Abs(candidate.Tick - expected) <= window)
                .MinBy(candidate => Math.Abs(candidate.Tick - expected));
            if (on is null)
            {
                continue;
            }

            var off = events.OfType<NoteOffEvent>()
                .FirstOrDefault(candidate => !claimed.Contains(candidate) && candidate.Channel == on.Channel && candidate.NoteKey == on.NoteKey && candidate.Tick >= on.Tick);
            claimed.Add(on);
            if (off is not null)
            {
                claimed.Add(off);
            }

            found.Add(new Match(on, off, values));
        }

        return found;
    }

    /// <summary>Changes the matched notes and puts every event of the track back in time order (one pass, so a whole song stays fast).</summary>
    private static void ChangeTrack(MidiTrack track, List<Match> matches)
    {
        var added = new List<MidiEvent>();
        foreach (var match in matches)
        {
            Change(match, added);
        }

        var all = track.Events.Concat(added).ToList();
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

    private static void Change(Match match, List<MidiEvent> added)
    {
        var (on, off, values) = match;
        double oldStart = on.Tick;
        double length = values.LengthTicks ?? (off is null ? 0 : off.Tick - oldStart);
        double start = Math.Max(0, oldStart + values.OffsetTicks);

        if (values.Velocity is { } velocity)
        {
            on.NoteVelocity = velocity;
            if (off is not null)
            {
                off.NoteVelocity = velocity;
            }
        }

        on.Tick = start;
        if (off is not null)
        {
            off.Tick = start + length;
        }

        double end = start + length;
        AddWheel(match, start, end, added);
        if (values.Keyswitch is { } keyswitch)
        {
            double keyswitchOff = Math.Max(start - 1, 0);
            double keyswitchOn = Math.Max(keyswitchOff - KeyswitchTicks, 0);
            added.Add(new NoteOnEvent(on.Track, keyswitchOn, on.Channel, keyswitch, KeyswitchVelocity));
            added.Add(new NoteOffEvent(on.Track, keyswitchOff, on.Channel, keyswitch, KeyswitchVelocity));
        }
    }

    private static void AddWheel(Match match, double start, double end, List<MidiEvent> added)
    {
        var points = match.Values.Wheel;
        if (points.Count == 0)
        {
            return;
        }

        foreach (var point in points)
        {
            added.Add(new PitchBendEvent(match.On.Track, start + point.Tick, match.On.Channel, point.Value + WheelCentre));
        }

        // The wheel belongs to the channel, so it goes back to the centre before the next note on that channel.
        double reset = Math.Max(end - 1, start + points[^1].Tick);
        added.Add(new PitchBendEvent(match.On.Track, reset, match.On.Channel, WheelCentre));
    }
}
