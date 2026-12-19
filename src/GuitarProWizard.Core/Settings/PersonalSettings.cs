namespace GuitarProWizard.Core.Settings;

/// <summary>
/// Settings that describe the person or the PC, not the job a preset does: choosing a preset never changes them. The window's list of
/// property names that do not turn a preset into "Custom" (SettingsViewModel.IsKeptAcrossPresets) names the same ones; keep both together.
/// </summary>
public static class PersonalSettings
{
    /// <summary>
    /// True for a setting (by its window property name) that a run never reads for its output: backup minutes, drag gap, processor cores and the New song text.
    /// Changing it does not make the results on screen out of date. Verify files can make a run fail, and the file types and subfolders choose
    /// which songs run, so those are not listed.
    /// </summary>
    public static bool DoesNotChangeRunOutput(string? propertyName) =>
        propertyName is "BackupMinutes" or "DragGapBars" or "ParallelFiles" or "NewSongTranscriber" or "NewSongCopyright" or "VelocityStep" or "ReopenLastSong";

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
