namespace GuitarProWizard.Core.Editing;

/// <summary>Messages of the App that name a key. They are made when they are shown, so they name the person's own key.</summary>
public static class KeySentences
{
    public static string BarLengthMarksOff => $"The bar length marks are off. Press {EditorKeys.ShortcutOf(EditorAction.CheckBarLengths)} to show them again.";

    public static string AppliesInRoll => $" It applies when the piano roll is shown ({EditorKeys.ShortcutOf(EditorAction.SwitchPianoRoll)}).";

    public static string MidiEntryOn =>
        $"Played keys now enter notes of the chosen length at the cursor. Keys held together enter one chord. {EditorKeys.ShortcutOf(EditorAction.Rest)} enters a rest.";

    /// <summary>Said with the switch for played keys, in the score and in the roll.</summary>
    public const string PlayAlongHint = "While the song plays they are written at the play line; switch it off to only play along.";

    /// <summary>After a played chord was written into a song that played, which stops the music.</summary>
    public const string PlayedKeysStoppedSentence =
        "The played keys were written into the song, so the music stopped. To only play along, switch MIDI keyboard off in the Note menu.";

    /// <summary>
    /// The sentence for switching played keys on: the roll enters notes of its grid step, the score of the chosen length.
    /// <paramref name="whyNoKeyboard"/> is "" when a MIDI keyboard is on; <paramref name="letterKeysPlay"/> is the roll's Keyboard piano.
    /// </summary>
    public static string MidiEntryOnFor(bool isRollShown, string whyNoKeyboard, bool letterKeysPlay = false)
    {
        string entry = isRollShown ? "Played keys now enter notes of the grid step at the cursor. Keys held together enter a chord." : MidiEntryOn;
        string letterKeys = letterKeysPlay ? " The letter keys play too." : "";
        return $"{entry} {PlayAlongHint}{letterKeys} {whyNoKeyboard}".TrimEnd();
    }

    /// <summary>What to say after a played chord: "" unless it was entered and the music stopped with it.</summary>
    public static string AfterPlayedChord(bool wasPlaying, bool wasEntered) => wasPlaying && wasEntered ? PlayedKeysStoppedSentence : "";

    public static string TapTempoHint => $"Tap tempo: keep tapping {EditorKeys.ShortcutOf(EditorAction.TapTempo)} or the Tap button to the beat.";
}
