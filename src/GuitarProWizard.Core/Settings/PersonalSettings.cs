namespace GuitarProWizard.Core.Settings;

/// <summary>
/// Settings that describe the person or the PC, not the job a preset does: choosing a preset never changes them. The window's list of
/// property names that do not turn a preset into "Custom" (SettingsViewModel.IsKeptAcrossPresets) names the same ones; keep both together.
/// </summary>
public static class PersonalSettings
{
    /// <summary>Copies the settings a preset never changes (backup minutes, drag gap, processor cores, Verify files and the add-on check) from the current settings.</summary>
    public static void CopyInto(WizardSettings preset, WizardSettings current)
    {
        preset.Output.BackupMinutes = current.Output.BackupMinutes;
        preset.Output.DragGapBars = current.Output.DragGapBars;
        preset.Run.ParallelFiles = current.Run.ParallelFiles;
        preset.Run.ValidateOutputs = current.Run.ValidateOutputs;
        preset.CheckedAddonVersion = current.CheckedAddonVersion;
    }
}
