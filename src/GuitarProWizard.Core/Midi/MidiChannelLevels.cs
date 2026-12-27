using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Core.Midi;

/// <summary>The volume (controller 7) and pan (controller 10) a part of a MIDI file is played with.</summary>
internal static class MidiChannelLevels
{
    public const int VolumeController = 7;
    public const int PanController = 10;

    // What MIDI plays with until a file says otherwise.
    public const int StartVolume = 100;
    public const int StartPan = 64;

    /// <summary>
    /// The value in force at the start of most notes of the part (of equally common ones the earlier one), not that of the first note: a track that fades in
    /// begins at 0. Null when the file sets none. The part's own track is asked first, then every track; of several channels the one with most notes counts.
    /// </summary>
    public static int? ValueOf(int controller, List<Melanchall.DryWetMidi.Interaction.Note> notes, List<TimedEvent> ownEvents, List<TimedEvent> allEvents)
    {
        var mainChannel = notes.GroupBy(note => note.Channel).MaxBy(group => group.Count())!;
        var changes = ChangesOf(ownEvents, mainChannel.Key, controller);
        if (changes.Count == 0)
        {
            changes = ChangesOf(allEvents, mainChannel.Key, controller);
        }

        if (changes.Count == 0)
        {
            return null;
        }

        int inForce = controller == VolumeController ? StartVolume : StartPan;
        int next = 0;
        var values = new List<int>();
        foreach (var note in mainChannel.OrderBy(note => note.Time))
        {
            while (next < changes.Count && changes[next].Time <= note.Time)
            {
                inForce = changes[next].Value;
                next++;
            }

            values.Add(inForce);
        }

        // Groups come in the order their value first appears, and the first of the largest ones wins.
        return values.GroupBy(value => value).MaxBy(group => group.Count())!.Key;
    }

    private static List<(long Time, int Value)> ChangesOf(List<TimedEvent> events, int channel, int controller) =>
        [.. events.Where(timed => timed.Event is ControlChangeEvent change && change.Channel == channel && change.ControlNumber == controller)
            .Select(timed => (timed.Time, (int)((ControlChangeEvent)timed.Event).ControlValue))];
}
