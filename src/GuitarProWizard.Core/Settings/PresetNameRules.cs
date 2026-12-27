namespace GuitarProWizard.Core.Settings;

/// <summary>The choice the "Save as preset" window makes for the Enter key.</summary>
public static class PresetNameRules
{
    /// <summary>With a saved preset picked and another name typed, Enter renames it; else it saves.</summary>
    public static bool IsRenameDefault(string? pickedName, string typedName) => pickedName is not null && typedName.Trim() != pickedName;

    /// <summary>
    /// The saved preset a typed name means, capitals aside; null when there is none. The exact name wins, as older files may hold two
    /// presets that differ only in capitals.
    /// </summary>
    public static string? SavedNameLike(IReadOnlyCollection<string> savedNames, string name) =>
        savedNames.Contains(name) ? name : savedNames.FirstOrDefault(saved => string.Equals(saved, name, StringComparison.OrdinalIgnoreCase));
}
