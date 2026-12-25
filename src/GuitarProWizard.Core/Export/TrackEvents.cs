using AlphaTab.Midi;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// Looks events up by their time in a MIDI track as alphaTab writes it: in the order of time. A step that asks for the events of one note at a time would
/// otherwise read the whole track again for every note.
/// </summary>
internal static class TrackEvents
{
    /// <summary>The events from one tick up to, and without, another.</summary>
    public static IEnumerable<MidiEvent> Between(MidiTrack midiTrack, double from, double to)
    {
        for (int index = FirstAt(midiTrack, from); index < midiTrack.Events.Count && midiTrack.Events[index].Tick < to; index++)
        {
            yield return midiTrack.Events[index];
        }
    }

    /// <summary>The place of the first event at this tick or later; the number of events when there is none.</summary>
    public static int FirstAt(MidiTrack midiTrack, double tick)
    {
        int low = 0;
        int high = midiTrack.Events.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (midiTrack.Events[middle].Tick < tick)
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
}
