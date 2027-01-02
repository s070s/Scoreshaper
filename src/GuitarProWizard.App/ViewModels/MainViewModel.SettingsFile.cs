using System.IO;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Analyzer;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>The Settings page's "Reset all settings" (after a question; the songs, folders and the files of their own stay) and "Show settings folder".</summary>
public sealed partial class MainViewModel
{
    private const string ResetQuestion =
        "Put every setting back to its first-start value?\n\n" +
        "The songs folder, the save folder, the key chosen for each song and the recent songs stay. " +
        "Your saved presets, patterns, tunings, bends, tables, kits, maps, track colours, templates and backup copies are not touched, and no song is changed. " +
        "The look, the Editor's own keys, the values typed last in the tool windows and every other choice go back to what a new install has.";

    private const string SettingsFolderMissingText = "The settings folder is not there yet. ScoreShaper makes it when it saves its settings.";

    private const string EmptyStoreQuestion = "Empty the store of the Analyzer? Your songs stay as they are. The next analysis reads them again, which takes longer.";
    private const string ResetWaitText = "A run is going. Reset the settings when it has finished.";

    [RelayCommand]
    private void ResetAllSettings()
    {
        if (!IsIdle)
        {
            Dialogs.ShowMessage(ResetWaitText);
            return;
        }

        if (!Dialogs.Ask(ResetQuestion, "Reset all settings"))
        {
            return;
        }

        WizardSettings fresh = SettingsReset.Fresh(Settings.ToSettings());
        isChangingQuietly = true;
        Settings.Load(fresh);
        isChangingQuietly = false;
        RefreshPresetNames(fresh.PresetName);
        AppLook.Apply(fresh.Look);
        EditorKeys.UseOverrides(fresh.Editor.KeyOverrides);
        EditorKeyList.ShowRows();
        lastSongsFolder = fresh.Input.InputFolder;
        lastGoodSongsFolder = fresh.Input.InputFolder;
        CheckSettings();
        Editor.ForgetToolValues();
        Editor.PianoRoll.ForgetKeyboardVelocity();
        MidiInputHub.StartAgain();
        SoundPage.ShowReset();
        ShowReplacedSettings();
        SaveLastSettings();
    }

    /// <summary>How much the Analyzer has stored; read anew each time the Settings open.</summary>
    public string AnalysisStoreText => AnalysisStore.SizeText(AnalysisStore.SizeOf(AnalysisStore.DefaultFolder));

    [RelayCommand]
    private void EmptyAnalysisStore()
    {
        if (!Dialogs.Ask(EmptyStoreQuestion, "Empty the store"))
        {
            return;
        }

        string problem;
        using (var results = AnalysisStore.Open(AnalysisStore.DefaultFolder))
        {
            problem = results.Empty();
        }

        OnPropertyChanged(nameof(AnalysisStoreText));
        if (problem.Length > 0)
        {
            Dialogs.ShowMessage(problem);
        }
    }

    [RelayCommand]
    private void ShowSettingsFolder()
    {
        if (!Directory.Exists(store.Folder))
        {
            Dialogs.ShowMessage(SettingsFolderMissingText);
            return;
        }

        string problem = Dialogs.OpenFolder(store.Folder, "the settings folder");
        if (problem.Length > 0)
        {
            Dialogs.ShowMessage(problem);
        }
    }
}
