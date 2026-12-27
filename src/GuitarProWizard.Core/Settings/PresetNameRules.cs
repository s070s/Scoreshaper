namespace GuitarProWizard.Core.Settings;

/// <summary>The choice the "Save as preset" window makes for the Enter key.</summary>
public static class PresetNameRules
{
    /// <summary>With a saved preset picked and another name typed, Enter renames it; else it saves.</summary>
    public static bool IsRenameDefault(string? pickedName, string typedName) => pickedName is not null && typedName.Trim() != pickedName;
}
