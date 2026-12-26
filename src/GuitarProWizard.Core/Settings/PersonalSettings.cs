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

    /// <summary>
    /// True when a change of the paper size leaves the chosen preset as it is: the paper belongs to the printer, so a ready preset keeps the
    /// present one. A preset the person saved brings its own paper.
    /// </summary>
    public static bool PaperChangeKeepsPreset(string? presetName) => presetName is not null && BuiltInPresets.Exists(presetName);

    /// <summary>
    /// Copies the settings a preset never changes (backup minutes, drag gap, processor cores, Verify files and the add-on check) from the current
    /// settings; a ready preset keeps the paper size too.
    /// </summary>
    public static void CopyInto(WizardSettings preset, WizardSettings current, string presetName)
    {
        if (PaperChangeKeepsPreset(presetName))
        {
            preset.Sheets.Paper = current.Sheets.Paper;
        }

        preset.Output.BackupMinutes = current.Output.BackupMinutes;
        preset.Output.DragGapBars = current.Output.DragGapBars;
        preset.Run.ParallelFiles = current.Run.ParallelFiles;
        preset.Run.ValidateOutputs = current.Run.ValidateOutputs;
        preset.CheckedAddonVersion = current.CheckedAddonVersion;
    }
}
