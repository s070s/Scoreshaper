namespace GuitarProWizard.Core.Settings;

/// <summary>The preset search box: which presets stay in the list for the text the buyer typed.</summary>
public static class PresetSearch
{
    /// <summary>True when the typed text (any letter case, extra spaces ignored) is part of the name, group or the preset's own description (not the added "Saves each file as Guitar Pro and MIDI." sentence). Empty text matches all.</summary>
    public static bool Matches(PresetInfo preset, string searchText)
    {
        string wanted = string.Join(' ', searchText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (wanted.Length == 0)
        {
            return true;
        }

        string ownDescription = preset.Description.Replace(PresetGuide.TwoFormatsText, "", StringComparison.Ordinal);
        return Contains(preset.Name, wanted) || Contains(preset.Group, wanted) || Contains(ownDescription, wanted);
    }

    private static bool Contains(string text, string wanted) => text.Contains(wanted, StringComparison.OrdinalIgnoreCase);
}
