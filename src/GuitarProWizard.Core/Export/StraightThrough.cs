using AlphaTab.Midi;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Makes the song's MIDI play straight through (the More menu's Play repeats switched off): every bar is played once, in the order it is written, so the
/// repeats, the endings and the jumps are left out. alphaTab writes each pass of a repeated bar into the MIDI; the later passes are cut out here and what
/// follows moves up. The song itself is never changed, and an export keeps its repeats (only the Editor's sound is made this way).
/// </summary>
internal static class StraightThrough
{
    /// <summary>
    /// Cuts every pass of a bar after its first out of <paramref name="midiFile"/>: the notes and settings inside the cut passes go, the later events move up by
    /// their length, and a note that sounds into a cut pass ends where the cut begins. Returns the bars that are left with their ticks moved up (the same list when
    /// nothing is cut). <paramref name="tickShift"/> is how far the writer moved the music from its bars' ticks.
    /// </summary>
    public static IReadOnlyList<PlayedMasterBar> Apply(MidiFile midiFile, IReadOnlyList<PlayedMasterBar> passes, double tickShift)
    {
        var seen = new HashSet<int>();
        var kept = new List<PlayedMasterBar>();
        var cuts = new List<(double Start, double End)>();
        double removed = 0;
        foreach (var pass in passes)
        {
            if (seen.Add((int)pass.Bar.Index))
            {
                kept.Add(new PlayedMasterBar(pass.StartTick - removed, pass.EndTick - removed, pass.Bar));
                continue;
            }

            cuts.Add((pass.StartTick + tickShift, pass.EndTick + tickShift));
            removed += pass.EndTick - pass.StartTick;
        }

        if (cuts.Count == 0)
        {
            return passes;
        }

        foreach (var track in midiFile.Tracks)
        {
            CutTrack(track, cuts);
        }

        return kept;
    }

    private static void CutTrack(MidiTrack track, List<(double Start, double End)> cuts)
    {
        // In time order, so a note that starts inside a cut loses its end too (wherever it is); the others that sound into a cut end where it begins.
        var droppedNotes = new Dictionary<(double Channel, double Key), int>();
        foreach (var midiEvent in track.Events.OrderBy(midiEvent => midiEvent.Tick).ToList())
        {
            double movedUp = 0;
            var inside = ((double Start, double MovedUpBefore)?)null;
            foreach (var (start, end) in cuts)
            {
                if (end <= midiEvent.Tick)
                {
                    movedUp += end - start;
                    continue;
                }

                inside = start <= midiEvent.Tick ? (start, movedUp) : null;
                break;
            }

            if (midiEvent is NoteOffEvent noteOff && DropsEnd(droppedNotes, (noteOff.Channel, noteOff.NoteKey)))
            {
                track.Events.Remove(midiEvent);
            }
            else if (inside is not { } cut)
            {
                midiEvent.Tick -= movedUp;
            }
            else if (midiEvent is NoteOffEvent)
            {
                midiEvent.Tick = cut.Start - cut.MovedUpBefore;
            }
            else
            {
                if (midiEvent is NoteOnEvent noteOn)
                {
                    var note = (noteOn.Channel, noteOn.NoteKey);
                    droppedNotes[note] = droppedNotes.GetValueOrDefault(note) + 1;
                }

                track.Events.Remove(midiEvent);
            }
        }
    }

    private static bool DropsEnd(Dictionary<(double Channel, double Key), int> droppedNotes, (double Channel, double Key) note)
    {
        if (droppedNotes.GetValueOrDefault(note) == 0)
        {
            return false;
        }

        droppedNotes[note]--;
        return true;
    }
}
