using System.Text.Json;

namespace GuitarProWizard.Core.Settings;

/// <summary>
/// Settings that describe the person or the PC, not the job a preset does: choosing a preset never changes them. Each list here decides one
/// thing; which changes do not turn a preset into "Custom" is a fourth list, MainViewModel.IsKeptAcrossPresets in the App.
/// </summary>
public static class PersonalSettings
{
    /// <summary>
    /// True for a setting (by its window property name) that a run never reads for its output: backup minutes, drag gap, processor cores and the New song text.
    /// Changing it does not make the results on screen out of date. Verify files can make a run fail, and the file types and subfolders choose
    /// which songs run, so those are not listed.
    /// This list decides only that. What a preset carries over is <see cref="CopyInto"/>; what keeps a preset from "Custom" is
    /// MainViewModel.IsKeptAcrossPresets.
    /// </summary>
    public static bool DoesNotChangeRunOutput(string? propertyName) =>
        propertyName is "BackupMinutes" or "DragGapBars" or "ParallelFiles" or "NewSongTranscriber" or "NewSongCopyright" or "VelocityStep" or "ReopenLastSong";

    /// <summary>
    /// A text of the settings a run reads, and nothing else: two equal texts plan the same files. Tips, the look, the Editor's songs and
    /// the like are not in it, nor the backup minutes and the drag gap.
    /// </summary>
    public static string RunKey(WizardSettings settings)
    {
        WizardSettings copy = settings.Clone();
        copy.Output.BackupMinutes = 0;
        copy.Output.DragGapBars = 0;
        var run = new WizardSettings
        {
            Input = copy.Input,
            Split = copy.Split,
            Match = copy.Match,
            Duplicates = copy.Duplicates,
            Tracks = copy.Tracks,
            Keep = copy.Keep,
            Pitch = copy.Pitch,
            Practice = copy.Practice,
            Library = copy.Library,
            Output = copy.Output,
            Sheets = copy.Sheets,
        };
        return JsonSerializer.Serialize(run, SettingsJsonContext.Default.WizardSettings);
    }

    /// <summary>
    /// What the results on screen belong to: two equal texts give the same results, so a setting that is changed and put back leaves them
    /// up to date. As <see cref="RunKey"/>, without the picked keys and with Verify files, which can fail a song.
    /// </summary>
    public static string ResultsKey(WizardSettings settings)
    {
        WizardSettings copy = settings.Clone();
        copy.Input.KeyChoices.Clear();
        // Concert pitch is kept with the Editor's settings, which a run reads only for the sheets it makes.
        bool hasSheetsAtConcertPitch = copy.Editor.ConcertPitch && copy.Sheets.MakeSheets && SettingRules.WritesSongFiles(copy.Output.Format);
        return RunKey(copy) + (copy.Run.ValidateOutputs ? " verified" : "") + (hasSheetsAtConcertPitch ? " concert pitch" : "");
    }

    /// <summary>
    /// What a measured speed of a run belongs to: the settings a run reads, without the folders and the chosen keys, so the same work in another
    /// folder takes it over.
    /// </summary>
    public static string SpeedKey(WizardSettings settings)
    {
        WizardSettings copy = settings.Clone();
        copy.Input.InputFolder = "";
        copy.Output.OutputFolder = "";
        copy.Input.KeyChoices.Clear();
        return RunKey(copy);
    }

    /// <summary>
    /// True when a change of the paper size leaves the chosen preset as it is: the paper belongs to the printer, so a ready preset keeps the
    /// present one. A preset the person saved brings its own paper.
    /// </summary>
    public static bool PaperChangeKeepsPreset(string? presetName) => presetName is not null && BuiltInPresets.Exists(presetName);

    /// <summary>
    /// Makes the settings of a chosen preset the ones that would be in force: choosing a preset keeps the songs folder (with subfolders, file types
    /// and key choices), the save folder and all that belongs to the person and the PC.
    /// </summary>
    /// <param name="shown">The settings as the window shows them, with cleaned folders.</param>
    /// <param name="current">The settings in force.</param>
    public static void CarryIntoPreset(WizardSettings preset, WizardSettings shown, WizardSettings current, string presetName)
    {
        preset.Input = shown.Input;
        preset.Output.OutputFolder = shown.Output.OutputFolder;
        preset.Run.ShowAllSettings = shown.Run.ShowAllSettings;
        // Tips already shown stay shown: they belong to the user, not to the preset.
        preset.SeenTips = [.. current.SeenTips];
        preset.Editor = current.Editor;
        // The look is the person's own, like the tips: a preset never changes it.
        preset.Look = current.Look;
        preset.MidiInput = current.MidiInput;
        preset.Sound = current.Sound;
        preset.PresetBeforeCustom = current.PresetBeforeCustom;
        // Backup minutes, drag gap, processor cores, Verify files and the add-on check belong to the person and the PC.
        CopyInto(preset, current, presetName);
        preset.PresetName = presetName;
    }

    /// <summary>
    /// Copies the settings a preset never changes (backup minutes, drag gap, processor cores, Verify files and the add-on check) from the current
    /// settings; a ready preset keeps the paper size too. This list decides only what is carried over when a preset is chosen: the Editor, the
    /// look, the MIDI keyboard and the sound are carried over by the caller (<see cref="CarryIntoPreset"/>). What keeps a preset from "Custom"
    /// is MainViewModel.IsKeptAcrossPresets; what keeps the results from being out of date is <see cref="DoesNotChangeRunOutput"/>.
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
