namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>What a letter key of the roll does before the roll's own keys are asked.</summary>
public enum RollLetterKey
{
    /// <summary>The key is the roll's own (or the Editor's).</summary>
    NotUsed,

    /// <summary>The rest key of a MIDI keyboard: the step place moves on with no note.</summary>
    MidiRest,

    /// <summary>A key of the computer keyboard as a piano.</summary>
    Piano,
}

/// <summary>The switches that decide it: Keyboard piano, Keyboard entry (off too while a take records) and a MIDI keyboard that is on.</summary>
public sealed record RollLetterKeySwitches(bool IsKeyboardPiano, bool EntersNotes, bool HasMidiKeyboard);

/// <summary>The rule for a letter key: the MIDI rest (BR-GH11) needs no Keyboard piano, the piano keys do.</summary>
public static class RollLetterKeys
{
    public static RollLetterKey Of(RollLetterKeySwitches switches, string keyName)
    {
        bool isRestKey = EditorKeys.Find(keyName, ctrl: false, shift: false)?.Action == EditorAction.Rest;
        if (isRestKey && switches.EntersNotes && switches.HasMidiKeyboard)
        {
            return RollLetterKey.MidiRest;
        }

        return switches.IsKeyboardPiano && RollComputerKeyboard.IsPianoKey(keyName) ? RollLetterKey.Piano : RollLetterKey.NotUsed;
    }
}
