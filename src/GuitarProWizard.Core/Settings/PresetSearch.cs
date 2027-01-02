using GuitarProWizard.Core.Library;

namespace GuitarProWizard.Core.Settings;

/// <summary>The preset search box: which presets stay in the list for the text the buyer typed.</summary>
public static class PresetSearch
{
    /// <summary>True when every typed word (any order, letter case, accents or not) is part of the name, group or the preset's own description (not the added "Saves each file as Guitar Pro and MIDI." sentence). Empty text matches all.</summary>
    public static bool Matches(PresetInfo preset, string searchText)
    {
        string ownDescription = preset.Description.Replace(PresetGuide.TwoFormatsText, "", StringComparison.Ordinal);
        string texts = $"{preset.Name}\n{preset.Group}\n{ownDescription}";
        return searchText.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).All(word => ShownText.Contains(texts, word));
    }
}
