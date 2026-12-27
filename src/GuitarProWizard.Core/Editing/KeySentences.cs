namespace GuitarProWizard.Core.Editing;

/// <summary>Messages of the App that name a key. They are made when they are shown, so they name the person's own key.</summary>
public static class KeySentences
{
    public static string BarLengthMarksOff => $"The bar length marks are off. Press {EditorKeys.ShortcutOf(EditorAction.CheckBarLengths)} to show them again.";

    public static string AppliesInRoll => $" It applies when the piano roll is shown ({EditorKeys.ShortcutOf(EditorAction.SwitchPianoRoll)}).";

    public static string MidiEntryOn =>
        $"Played keys now enter notes of the chosen length at the cursor. Keys held together enter one chord. {EditorKeys.ShortcutOf(EditorAction.Rest)} enters a rest.";

    public static string TapTempoHint => $"Tap tempo: keep tapping {EditorKeys.ShortcutOf(EditorAction.TapTempo)} or the Tap button to the beat.";
}
