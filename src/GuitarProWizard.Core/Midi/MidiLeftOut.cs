using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Core.Midi;

/// <summary>Names, in one warning, what a MIDI file holds and the song does not take over, because a save would write the file back without it.</summary>
internal static class MidiLeftOut
{
    private const int BankController = 0;
    private const int VolumeController = 7;
    private const int PanController = 10;
    private const int ExpressionController = 11;
    private const int FineBankController = 32;
    private const int PedalController = 64;
    private const int PedalDown = 64;
    private const int FullExpression = 127;
    private const int DrumChannel = 9;

    // The drum kits of General MIDI by their sound number; 0 is the standard kit.
    private static readonly Dictionary<int, string> DrumKitNames = new()
    {
        [8] = "room",
        [16] = "power",
        [24] = "electronic",
        [25] = "TR-808",
        [32] = "jazz",
        [40] = "brush",
        [48] = "orchestra",
        [56] = "sound effects",
    };

    /// <param name="eventsInTimeOrder">The events of every track.</param>
    public static void Warn(IReadOnlyList<TimedEvent> eventsInTimeOrder, List<string> warnings)
    {
        var events = eventsInTimeOrder.Select(timed => timed.Event).ToList();
        var controls = events.OfType<ControlChangeEvent>().ToList();
        string drumKit = DrumKitOf(eventsInTimeOrder);
        (bool IsThere, string Name)[] kinds =
        [
            (controls.Any(control => control.ControlNumber == PedalController && control.ControlValue >= PedalDown), "the pedal"),
            (events.OfType<LyricEvent>().Any(), "lyrics"),
            (events.OfType<MarkerEvent>().Any(), "markers"),
            (ChangesVolumeOrPan(eventsInTimeOrder), "volume or pan changes"),
            (controls.Any(control => control.ControlNumber == ExpressionController && control.ControlValue != FullExpression), "expression"),
            (controls.Any(IsSoundVariation), "sound variations"),
            // Last, because of its remark in brackets. A Guitar Pro file and a run cannot keep the number.
            (drumKit.Length > 0, $"{drumKit} (only the Editor keeps it, for Play and MIDI files)"),
        ];
        var names = kinds.Where(kind => kind.IsThere).Select(kind => kind.Name).ToList();
        if (names.Count == 0)
        {
            return;
        }

        string list = names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";
        warnings.Add($"Not taken over from this MIDI file: {list}.");
    }

    /// <summary>"the brush drum kit" when the drum channel plays notes with another kit than the standard one, else "".</summary>
    private static string DrumKitOf(IReadOnlyList<TimedEvent> eventsInTimeOrder)
    {
        var change = MidiInstruments.ChangesOf(eventsInTimeOrder, DrumChannel).FirstOrDefault(found => found.Program != 0);
        if (change is null || !eventsInTimeOrder.Select(timed => timed.Event).OfType<NoteOnEvent>().Any(note => (int)note.Channel == DrumChannel))
        {
            return "";
        }

        int number = change.Program;
        return DrumKitNames.TryGetValue(number, out string? name) ? $"the {name} drum kit" : $"drum kit {number}";
    }

    private static bool IsSoundVariation(ControlChangeEvent control) =>
        (control.ControlNumber == BankController || control.ControlNumber == FineBankController) && control.ControlValue != 0;

    /// <summary>True when a volume or pan gets another value after the first note of its channel.</summary>
    private static bool ChangesVolumeOrPan(IReadOnlyList<TimedEvent> eventsInTimeOrder)
    {
        var firstNotes = eventsInTimeOrder.Where(timed => timed.Event is NoteOnEvent)
            .GroupBy(timed => (int)((NoteOnEvent)timed.Event).Channel)
            .ToDictionary(channel => channel.Key, channel => channel.First().Time);
        var values = new Dictionary<(int Channel, int Controller), int>();
        foreach (var timed in eventsInTimeOrder)
        {
            if (timed.Event is not ControlChangeEvent control || (control.ControlNumber != VolumeController && control.ControlNumber != PanController))
            {
                continue;
            }

            var setting = ((int)control.Channel, (int)control.ControlNumber);
            bool isNewValue = !values.TryGetValue(setting, out int before) || before != control.ControlValue;
            values[setting] = control.ControlValue;
            if (isNewValue && firstNotes.TryGetValue(control.Channel, out long firstNote) && timed.Time > firstNote)
            {
                return true;
            }
        }

        return false;
    }
}
