using GuitarProWizard.Core.Export;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The main window: presets, settings checks, folders. MainViewModel.Run.cs holds Preview/Process.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly SettingsStore store = new();
    private Dictionary<string, WizardSettings> userPresets;

    /// <summary>True while the program itself changes settings or the preset, so it is not seen as a manual change.</summary>
    private bool isChangingQuietly;

    [ObservableProperty]
    private string? selectedPreset;

    [ObservableProperty]
    private FieldErrors errors = FieldErrors.None;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(ProcessCommand), nameof(MoveChosenSongsCommand))]
    private bool hasProblems;

    public MainViewModel()
    {
        WizardSettings startSettings = LoadStartSettings();
        userPresets = LoadUserPresets();
        Settings = new SettingsViewModel(startSettings);
        Settings.PropertyChanged += OnSettingsChanged;
        RefreshPresetNames(startSettings.PresetName);
        CheckSettings();
    }

    public SettingsViewModel Settings { get; }

    public ObservableCollection<string> PresetNames { get; } = [];

    /// <summary>All problem messages, shown as a summary in the run area.</summary>
    public ObservableCollection<string> Problems { get; } = [];

    /// <summary>Saves the current settings so they come back at the next start.</summary>
    public void SaveLastSettings()
    {
        try
        {
            store.SaveLast(Settings.ToSettings());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AddLog($"Could not save the settings: {exception.Message}");
        }
    }

    // ----- Presets -----

    partial void OnSelectedPresetChanged(string? value)
    {
        if (isChangingQuietly || value is null || value == BuiltInPresets.CustomPresetName)
        {
            return;
        }

        ApplyPreset(value);
    }

    private void ApplyPreset(string presetName)
    {
        WizardSettings? presetSettings = CreatePresetSettings(presetName);
        if (presetSettings is null)
        {
            return;
        }

        // Choosing a preset keeps the whole Input tab (folder, subfolders, file types) and the output folder.
        presetSettings.Input = Settings.ToSettings().Input;
        presetSettings.Output.OutputFolder = Settings.OutputFolder;
        presetSettings.PresetName = presetName;

        isChangingQuietly = true;
        Settings.Load(presetSettings);
        isChangingQuietly = false;
        CheckSettings();
    }

    private WizardSettings? CreatePresetSettings(string presetName)
    {
        if (BuiltInPresets.Exists(presetName))
        {
            return BuiltInPresets.Create(presetName);
        }

        if (userPresets.TryGetValue(presetName, out WizardSettings? userSettings))
        {
            return userSettings.Clone();
        }

        return null;
    }

    [RelayCommand]
    private void SavePreset()
    {
        string? presetName = Dialogs.AskPresetName();
        if (presetName is null)
        {
            return;
        }

        string problem = CheckPresetName(presetName);
        if (problem.Length > 0)
        {
            Dialogs.ShowMessage(problem);
            return;
        }

        bool replaces = userPresets.ContainsKey(presetName);
        if (replaces && !Dialogs.Confirm($"A saved preset named \"{presetName}\" already exists. Replace it?"))
        {
            return;
        }

        try
        {
            store.SaveUserPreset(presetName, Settings.ToSettings());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Dialogs.ShowMessage($"Could not save the preset: {exception.Message}");
            return;
        }

        userPresets = LoadUserPresets();
        RefreshPresetNames(presetName);
    }

    private static string CheckPresetName(string presetName)
    {
        if (presetName.Length == 0)
        {
            return "Please enter a name for the preset.";
        }

        bool isReservedName = BuiltInPresets.IsReservedName(presetName);
        if (isReservedName)
        {
            return "That name belongs to a built-in preset. Please choose another name.";
        }

        return "";
    }

    /// <summary>Rebuilds the preset list (built-in, then saved, then Custom) and selects the given one.</summary>
    private void RefreshPresetNames(string presetToSelect)
    {
        isChangingQuietly = true;
        PresetNames.Clear();
        foreach (string name in BuiltInPresets.Names)
        {
            PresetNames.Add(name);
        }

        foreach (string name in userPresets.Keys.Order())
        {
            bool isReservedName = BuiltInPresets.IsReservedName(name);
            if (!isReservedName)
            {
                PresetNames.Add(name);
            }
        }

        PresetNames.Add(BuiltInPresets.CustomPresetName);
        string knownPreset = PresetNames.Contains(presetToSelect) ? presetToSelect : BuiltInPresets.CustomPresetName;
        SelectedPreset = knownPreset;
        Settings.PresetName = knownPreset;
        isChangingQuietly = false;
    }

    // ----- Settings changes and checks -----

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (isChangingQuietly)
        {
            return;
        }

        if (!IsFolderSetting(eventArgs.PropertyName))
        {
            MarkAsCustom();
        }

        CheckSettings();
    }

    /// <summary>Folders and key choices are kept when presets change, so changing them does not make the preset "Custom".</summary>
    private static bool IsFolderSetting(string? propertyName) =>
        propertyName == nameof(SettingsViewModel.InputFolder) || propertyName == nameof(SettingsViewModel.OutputFolder)
        || propertyName == nameof(SettingsViewModel.KeyChoices);

    private void MarkAsCustom()
    {
        if (SelectedPreset == BuiltInPresets.CustomPresetName)
        {
            return;
        }

        isChangingQuietly = true;
        SelectedPreset = BuiltInPresets.CustomPresetName;
        Settings.PresetName = BuiltInPresets.CustomPresetName;
        isChangingQuietly = false;
    }

    private void CheckSettings()
    {
        List<SettingsProblem> problems = ValidateSettings(Settings.ToSettings());
        Errors = new FieldErrors(problems);
        Settings.ShowOperationErrors(problems);
        Problems.Clear();
        foreach (SettingsProblem problem in problems)
        {
            Problems.Add(problem.Message);
        }

        HasProblems = problems.Count > 0;
    }

    private static List<SettingsProblem> ValidateSettings(WizardSettings settings) => SettingsValidator.Validate(settings);

    // ----- Folders -----

    [RelayCommand]
    private void BrowseInputFolder()
    {
        string? folder = Dialogs.PickFolder("Choose the folder with your Guitar Pro files", Settings.InputFolder);
        if (folder is not null)
        {
            Settings.InputFolder = folder;
        }
    }

    [RelayCommand]
    private void BrowseOutputFolder()
    {
        string? folder = Dialogs.PickFolder("Choose where the new files go", Settings.OutputFolder);
        if (folder is not null)
        {
            Settings.OutputFolder = folder;
        }
    }

    [RelayCommand]
    private void OpenOutputFolder()
    {
        string folder = Settings.OutputFolder;
        if (!Directory.Exists(folder))
        {
            AddLog("The output folder does not exist yet.");
            return;
        }

        string problem = Dialogs.OpenFolder(folder);
        if (problem.Length > 0)
        {
            AddLog(problem);
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void CleanOutputFolder()
    {
        try
        {
            AskAndCleanOutputFolder();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            AddLog($"Could not clean everything (a file may be open in another program, or a folder may be locked): {error.Message}");
        }
    }

    private void AskAndCleanOutputFolder()
    {
        var plan = OutputCleaner.Plan(Settings.OutputFolder, Settings.InputFolder);
        if (plan.Problem.Length > 0)
        {
            AddLog(plan.Problem);
            return;
        }

        if (plan.Files.Count == 0 && !plan.HasReports)
        {
            AddLog("The output folder has no Guitar Pro or MIDI files to clean.");
            return;
        }

        string reportsText = plan.HasReports ? " and the reports" : "";
        string question = $"Delete {plan.Files.Count} Guitar Pro and MIDI files{reportsText} from\n{plan.Folder}?\n\n" +
            "Other files in that folder are kept. Deleted files cannot be restored.";
        if (!Dialogs.Confirm(question))
        {
            return;
        }

        int deleted = OutputCleaner.Clean(plan);
        Results = [];
        RunNotice = "";
        AddLog($"Cleaned the output folder: {deleted} files deleted{reportsText}.");
    }

    // ----- Start-up loading -----

    private WizardSettings LoadStartSettings()
    {
        try
        {
            return store.LoadLast();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new WizardSettings();
        }
    }

    private Dictionary<string, WizardSettings> LoadUserPresets()
    {
        try
        {
            return store.LoadUserPresets();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
