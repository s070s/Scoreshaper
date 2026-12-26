using AlphaTab.Midi;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// alphaTab takes the delay of a strummed string away from the note's length with no lower limit, and a note before a grace note can lose all its length.
/// Such a note would stop before it starts and sound on until its pitch is played again. A strum too slow for its chord is pressed together, and every
/// note gets a short sound at least. A song without such notes is not touched.
/// </summary>
internal static class ShortNotes
{
    private const double ShortestSound = 30;

    public static void Apply(Score score, MidiFile midiFile, MidiTickLookup lookup, double tickShift, Dictionary<NoteOnEvent, NoteOffEvent> pairs)
    {
        var changedTracks = new HashSet<int>();
        foreach (var track in score.Tracks.Where(track => track.Index < midiFile.Tracks.Count))
        {
            if (PressStrums(track, midiFile.Tracks[(int)track.Index], lookup, tickShift, pairs))
            {
                changedTracks.Add((int)track.Index);
            }
        }

        foreach (var (on, off) in pairs)
        {
            if (off.Tick < on.Tick + ShortestSound)
            {
                off.Tick = on.Tick + ShortestSound;
                changedTracks.Add((int)on.Track);
            }
        }

        // The moved events are put in time order again.
        foreach (int index in changedTracks.Where(index => index < midiFile.Tracks.Count))
        {
            NotePerformanceMidi.Rewrite(midiFile.Tracks[index], midiFile.Tracks[index].Events);
        }
    }

    /// <summary>True when a strum of the track was pressed together.</summary>
    private static bool PressStrums(
        Track track, MidiTrack midiTrack, MidiTickLookup lookup, double tickShift, Dictionary<NoteOnEvent, NoteOffEvent> pairs)
    {
        var strummed = ScoreFacts.AllBeats(track).Where(IsStrummed).ToList();
        if (strummed.Count == 0)
        {
            return false;
        }

        var noteOns = midiTrack.Events.OfType<NoteOnEvent>().OrderBy(on => on.Tick).ToList();
        bool isPressed = false;
        foreach (var beat in strummed)
        {
            foreach (var pass in lookup.MasterBars.Where(pass => pass.MasterBar == beat.Voice.Bar.MasterBar))
            {
                isPressed |= Press(beat, pass.Start + beat.PlaybackStart + tickShift, noteOns, pairs);
            }
        }

        return isPressed;
    }

    private static bool IsStrummed(Beat beat) =>
        beat.BrushType != BrushType.None && beat.BrushDuration > 0 && beat.Notes.Count > 1 && !beat.HasRasgueado;

    /// <summary>Moves the strings of one strum closer together, when the last one would start too late for the shortest note of the chord.</summary>
    private static bool Press(Beat beat, double start, List<NoteOnEvent> noteOns, Dictionary<NoteOnEvent, NoteOffEvent> pairs)
    {
        var strings = new List<NoteOnEvent>();
        double shortest = beat.PlaybackDuration;
        foreach (var note in beat.Notes.Where(NoteEvents.HasOwnStart))
        {
            var on = FirstOfKey(noteOns, NotePerformanceMidi.KeyOf(note), start, start + beat.BrushDuration);
            if (on is null || !pairs.TryGetValue(on, out var off))
            {
                continue;
            }

            strings.Add(on);
            // The end of a trill or tremolo note's first stroke is not the end of the note.
            if (!NoteStrokes.IsPlayedInStrokes(note))
            {
                shortest = Math.Min(shortest, off.Tick - start);
            }
        }

        double lastDelay = strings.Select(on => on.Tick - start).DefaultIfEmpty().Max();
        double room = Math.Max(0, shortest - ShortestSound);
        if (lastDelay <= room)
        {
            return false;
        }

        foreach (var on in strings)
        {
            on.Tick = start + Math.Floor((on.Tick - start) * room / lastDelay);
        }

        return true;
    }

    private static NoteOnEvent? FirstOfKey(List<NoteOnEvent> noteOns, double key, double from, double to)
    {
        for (int position = NotePerformanceMidi.FirstAtOrAfter(noteOns, from); position < noteOns.Count && noteOns[position].Tick <= to; position++)
        {
            if (noteOns[position].NoteKey == key)
            {
                return noteOns[position];
            }
        }

        return null;
    }
}
