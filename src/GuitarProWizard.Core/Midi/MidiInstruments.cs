using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Core.Midi;

/// <summary>
/// The instrument changes of a MIDI file: which instrument a channel plays at its first note, and which changes come later.
/// The lists of events it takes are in time order.
/// </summary>
internal static class MidiInstruments
{
    private const int DrumChannel = 9;
    private const int StandardKit = 0;

    /// <summary>The number alphaTab marks on a drum track that names no instrument. It says nothing about the kit.</summary>
    private const int UnnamedDrumMark = 25;

    public static List<MidiProgramChange> ChangesOf(IEnumerable<TimedEvent> events, int channel)
    {
        List<MidiProgramChange> changes =
            [.. events.Where(timed => timed.Event is ProgramChangeEvent change && change.Channel == channel)
                .Select(timed => new MidiProgramChange(timed.Time, (int)((ProgramChangeEvent)timed.Event).ProgramNumber))];
        if (channel != DrumChannel)
        {
            return changes;
        }

        // A saved drum track sets its own kit and then, at the same tick, that mark: the standard kit stays the kit.
        var standardTicks = changes.Where(change => change.Program == StandardKit).Select(change => change.Tick).ToHashSet();
        changes.RemoveAll(change => change.Program == UnnamedDrumMark && standardTicks.Contains(change.Tick));
        return changes;
    }

    /// <summary>
    /// The last change at or before the first note, in the channel's own track, else in any track; only when there is none, the first
    /// later one. Null = the channel never gets an instrument.
    /// </summary>
    public static int? AtFirstNote(List<MidiProgramChange> own, List<MidiProgramChange> everywhere, long firstNote)
    {
        var change = own.LastOrDefault(found => found.Tick <= firstNote)
            ?? everywhere.LastOrDefault(found => found.Tick <= firstNote)
            ?? own.FirstOrDefault()
            ?? everywhere.FirstOrDefault();
        return change?.Program;
    }

    /// <summary>The changes of the channels after the first note, without those that keep the instrument that plays already.</summary>
    public static IEnumerable<MidiProgramChange> Later(IReadOnlyList<TimedEvent> allEvents, IEnumerable<int> channels, long firstNote, int program)
    {
        var changes = channels.SelectMany(channel => ChangesOf(allEvents, channel))
            .Where(change => change.Tick > firstNote)
            .OrderBy(change => change.Tick);
        int playing = program;
        foreach (var change in changes)
        {
            if (change.Program != playing)
            {
                playing = change.Program;
                yield return change;
            }
        }
    }
}
