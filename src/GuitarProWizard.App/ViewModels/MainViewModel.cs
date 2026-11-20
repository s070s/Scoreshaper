using GuitarProWizard.Core.Export;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Data;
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
    [NotifyPropertyChangedFor(nameof(SelectedPresetDescription))]
    private string? selectedPreset;

    /// <summary>The settings tab on show; the Start tab (0) when the other tabs are hidden.</summary>
    [ObservableProperty]
    private int selectedSettingsTab;

    /// <summary>Settings problems on tabs that are hidden while "Show all settings" is off.</summary>
    [ObservableProperty]
    private bool problemsAreHidden;

    [ObservableProperty]
    private FieldErrors errors = FieldErrors.None;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(ProcessCommand), nameof(MoveChosenSongsCommand),
        nameof(ToggleWatchCommand))]
    private bool hasProblems;

    public MainViewModel()
    {
        WizardSettings startSettings = LoadStartSettings();
        userPresets = LoadUserPresets();
        Settings = new SettingsViewModel(startSettings);
        Settings.PropertyChanged += OnSettingsChanged;
        player.Finished += OnPlayerFinished;
        PresetView = CollectionViewSource.GetDefaultView(PresetItems);
        PresetView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(PresetInfo.Group)));
        RefreshPresetNames(startSettings.PresetName);
        CheckSettings();
    }

    public SettingsViewModel Settings { get; }

    /// <summary>Every preset with its group and description; shown grouped in the Start tab's "What to do" list.</summary>
    public ObservableCollection<PresetInfo> PresetItems { get; } = [];

    public ICollectionView PresetView { get; }

    /// <summary>One plain sentence about what the chosen preset does.</summary>
    public string SelectedPresetDescription => SelectedPreset is null ? "" : PresetGuide.Describe(SelectedPreset).Description;

    /// <summary>Fields that are on the Start tab, so their problems are never hidden.</summary>
    private static readonly HashSet<string> StartTabFields = ["Input.InputFolder", "Input.FileTypes", "Output.OutputFolder"];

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

        // Choosing a preset keeps the songs folder (with subfolders, file types and key choices), the output folder and
        // whether every settings tab is shown.
        presetSettings.Input = Settings.ToSettings().Input;
        presetSettings.Output.OutputFolder = Settings.OutputFolder;
        presetSettings.Run.ShowAllSettings = Settings.ShowAllSettings;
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
        var names = new List<string>(BuiltInPresets.Names);
        names.AddRange(userPresets.Keys.Order().Where(name => !BuiltInPresets.IsReservedName(name)));
        names.Add(BuiltInPresets.CustomPresetName);
        PresetItems.Clear();
        foreach (string name in names)
        {
            PresetItems.Add(PresetGuide.Describe(name));
        }

        string knownPreset = names.Contains(presetToSelect) ? presetToSelect : BuiltInPresets.CustomPresetName;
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

        if (!IsKeptAcrossPresets(eventArgs.PropertyName))
        {
            MarkAsCustom();
        }

        if (eventArgs.PropertyName == nameof(SettingsViewModel.ShowAllSettings) && !Settings.ShowAllSettings)
        {
            SelectedSettingsTab = 0;
        }

        CheckSettings();
    }

    /// <summary>
    /// Folders, key choices and "Show all settings" are kept when presets change, so changing them does not make the
    /// preset "Custom".
    /// </summary>
    private static bool IsKeptAcrossPresets(string? propertyName) =>
        propertyName == nameof(SettingsViewModel.InputFolder) || propertyName == nameof(SettingsViewModel.OutputFolder)
        || propertyName == nameof(SettingsViewModel.KeyChoices) || propertyName == nameof(SettingsViewModel.ShowAllSettings);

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
        ProblemsAreHidden = !Settings.ShowAllSettings && problems.Any(problem => !StartTabFields.Contains(problem.Field));
    }

    private static List<SettingsProblem> ValidateSettings(WizardSettings settings) => SettingsValidator.Validate(settings);

    // ----- Folders -----

    [RelayCommand]
    private void BrowseInputFolder()
    {
        string? folder = Dialogs.PickFolder("Choose the folder with your songs", Settings.InputFolder);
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
            AddLog("The save folder does not exist yet: press Process first.");
            return;
        }

        string problem = Dialogs.OpenFolder(folder, "the save folder");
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
            AddLog("There are no results to delete in the save folder.");
            return;
        }

        string reportsText = plan.HasReports ? " and the reports" : "";
        string question = $"Delete {plan.Files.Count} Guitar Pro and MIDI files{reportsText} from\n{plan.Folder}?\n\n" +
            "Other files in that folder are kept. Deleted files cannot be restored.";
        if (!Dialogs.Confirm(question))
        {
            return;
        }

        StopPlaying("");
        int deleted = OutputCleaner.Clean(plan);
        Results = [];
        RunNotice = "";
        AddLog($"Deleted the results: {deleted} files{reportsText}.");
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
