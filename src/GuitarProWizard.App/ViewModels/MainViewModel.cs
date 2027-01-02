using GuitarProWizard.Core.Export;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Help;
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

    /// <summary>The page of All settings on show (its position in the navigation list, see SettingsPages), while "All settings" is open.</summary>
    [ObservableProperty]
    private int selectedSettingsTab;

    /// <summary>Settings problems on tabs that are not on screen because "All settings" is closed.</summary>
    [ObservableProperty]
    private bool problemsAreHidden;

    [ObservableProperty]
    private FieldErrors errors = FieldErrors.None;

    /// <summary>Any problem at all, also one the window does not show yet (an empty folder box): Preview and Process wait for it.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand), nameof(ProcessCommand), nameof(MoveChosenSongsCommand),
        nameof(ToggleWatchCommand), nameof(RunAgainAndReplaceCommand))]
    private bool hasProblems;

    /// <summary>A wrong value in the closed "Fine tuning" group of the Split page: the group opens so the red line is seen.</summary>
    [ObservableProperty]
    private bool hasFineTuningProblem;

    /// <summary>The "Fine tuning" group is open: by hand, or for a wrong value.</summary>
    [ObservableProperty]
    private bool isFineTuningOpen;

    partial void OnHasFineTuningProblemChanged(bool value)
    {
        if (value)
        {
            IsFineTuningOpen = true;
        }
    }

    // A closed group hides its red lines, so the list at the top has to say them.
    partial void OnIsFineTuningOpenChanged(bool value) => CheckSettings();

    /// <summary>Problems that are in the list in the run area (the red settings notice); false while there is nothing to list.</summary>
    [ObservableProperty]
    private bool hasListedProblems;

    /// <summary>The save folder exists, so there can be results to open or delete.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenOutputFolderCommand), nameof(CleanOutputFolderCommand))]
    [NotifyPropertyChangedFor(nameof(OpenResultsHint), nameof(DeleteResultsHint))]
    private bool saveFolderExists;

    /// <summary>"Saved as ..." under the preset list after "Save as preset"; "" when there is nothing to say.</summary>
    [ObservableProperty]
    private string savedPresetNote = "";

    /// <summary>Folder boxes the buyer has typed in or browsed; an empty one is only reported after that.</summary>
    private readonly HashSet<string> touchedFields = [];

    private const string SaveFolderMissingHint = "The save folder is not there. Process makes it; if you renamed or moved it, press Change… in step 3 and choose it.";

    /// <summary>The first thing that keeps Preview and Process greyed, also when the window does not show it as a problem yet; "" when nothing does.</summary>
    private string firstProblemMessage = "";
    private string firstProblemField = "";

    /// <summary>What F5 and Ctrl+Enter say when they cannot run; "" when they can.</summary>
    public string NotReadyText => NotReadyReason() ?? "";

    public bool IsSongsFolderWrong => firstProblemField == InputFolderField;

    public bool IsSaveFolderWrong => firstProblemField == OutputFolderField;

    public string PreviewButtonHint => NotReadyReason() ?? AppKeys.WithKey("See what would happen; nothing is written", AppKeyAction.Preview);

    public string ProcessButtonHint => NotReadyReason() ?? AppKeys.WithKey("Make the new files", AppKeyAction.Process);

    public string WatchButtonHint => ProductInfo.IsDemo ? DemoLimits.FeatureSentence(FullVersionFeature.WatchFolder)
        : IsWatching ? "Stop processing new songs."
        : NotReadyReason() ?? "Process new or finished songs as soon as they appear in the songs folder; settings lock, so keep this window open.";

    /// <summary>Why the buttons that start a run are greyed, or null when they are ready; the buttons and their tooltips both ask this.</summary>
    private string? NotReadyReason() => RunInfoTexts.NotReadyReason(IsRunning, IsWatching, firstProblemMessage);

    public string OpenResultsHint => SaveFolderExists ? "Open the save folder in Explorer." : SaveFolderMissingHint;

    // Delete results does not need right settings, only that nothing is being made.
    public string DeleteResultsHint => RunInfoTexts.NotReadyReason(IsRunning, IsWatching, "") ?? (SaveFolderExists
        ? "Move the files and reports this app made in the save folder to the Recycle Bin; asks first, keeps other files."
        : SaveFolderMissingHint);

    public MainViewModel()
    {
        WizardSettings startSettings = LoadStartSettings();
        store.KeepRenamedPresets(startSettings);
        userPresets = LoadUserPresets();
        Settings = new SettingsViewModel(startSettings);
        Editor = new EditorViewModel(() => (Settings.InputFolder, Settings.OutputFolder), () => Settings.CurrentSettings.Editor, SaveLastSettings,
            () => Settings.CurrentSettings.Output.BackupMinutes, SaveLastSettingsQuickly, () => Settings.CurrentSettings.Sheets);
        Editor.ShowEditorInFront = ShowEditorInFront;
        Editor.SongsFolderInput = () => Settings.CurrentSettings.Input;
        Editor.PropertyChanged += OnEditorPropertyChanged;
        Midi = new MidiInputViewModel(() => Settings.CurrentSettings.MidiInput, SaveLastSettings, SaveLastSettingsQuickly);
        SoundDevice.ChoiceOf = () => Settings.CurrentSettings.Sound;
        SoundPage = new SoundViewModel(() => Settings.CurrentSettings.Sound, SaveLastSettings);
        SoundDevice.Notice += ShowSoundNotice;
        // The person's own Editor keys are live from the start; the page keeps them in the settings and saves them itself.
        GuitarProWizard.Core.Editing.EditorKeys.UseOverrides(startSettings.Editor.KeyOverrides);
        EditorKeyList = new EditorKeysViewModel(() => Settings.CurrentSettings.Editor.KeyOverrides, SaveLastSettings,
            () => Dialogs.Ask("Put every key back to its default?\n\nEvery Editor action gets its default key again. The keys you chose are lost.", "Reset all keys"));
        Audio = new AudioViewModel(() => Settings.CurrentSettings, SaveLastSettings, () => FolderPaths.Clean(Settings.InputFolder), OpenSongInEditorArea, BrowseInputFolder);
        lastSongsFolder = startSettings.Input.InputFolder;
        lastGoodSongsFolder = startSettings.Input.InputFolder;
        AppLook.Apply(startSettings.Look);
        ShowDemoPlaces();
        // Settings saved before the save folder filled itself in (or edited by hand) can have songs but no save folder.
        if (FolderPaths.Clean(Settings.OutputFolder).Length == 0)
        {
            Settings.OutputFolder = DefaultSaveFolder.For(Settings.InputFolder);
        }

        Settings.PropertyChanged += OnSettingsChanged;
        // A run can make the save folder, so the buttons that need it look again when a run starts and ends.
        PropertyChanged += OnOwnPropertyChanged;
        player.Finished += OnPlayerFinished;
        PresetView = CollectionViewSource.GetDefaultView(PresetItems);
        PresetView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(PresetInfo.Group)));
        PresetView.Filter = IsShownInPresetList;
        RefreshPresetNames(startSettings.PresetName);
        LoadGetStartedRows();
        CheckSettings();
        ShowSettingsLoadProblem();
        ShowSettingsResetNotice();
    }

    public SettingsViewModel Settings { get; }

    /// <summary>Every preset with its group and description; shown grouped in the "What to do" list.</summary>
    public ObservableCollection<PresetInfo> PresetItems { get; } = [];

    public ICollectionView PresetView { get; }

    /// <summary>One plain sentence about what the chosen preset does.</summary>
    public string SelectedPresetDescription => (PresetItems.FirstOrDefault(item => item.Name == SelectedPreset) ?? PresetGuide.Describe(SelectedPreset ?? BuiltInPresets.CustomPresetName)).Description;

    /// <summary>Fields that are on the front page (the three step cards), so their problems are always shown next to them.</summary>
    private const string InputFolderField = "Input.InputFolder";
    private const string OutputFolderField = "Output.OutputFolder";

    private static readonly HashSet<string> FrontPageFields = [InputFolderField, "Input.FileTypes", OutputFolderField];

    /// <summary>All problem messages, shown as a summary in the run area.</summary>
    public ObservableCollection<string> Problems { get; } = [];

    /// <summary>Saves the current settings so they come back at the next start.</summary>
    public void SaveLastSettings() => SaveLastSettings(flushToDisk: true);

    /// <summary>For a change that comes many times in a row (zoom, a slider, the wheel): saved once after the burst, without waiting for the disk.</summary>
    private void SaveLastSettingsQuickly() => (quickSave ??= SaveTimer.For(() => SaveLastSettings(flushToDisk: false))).Ask();

    private GuitarProWizard.Core.Editing.DelayedSave? quickSave;

    private void SaveLastSettings(bool flushToDisk)
    {
        try
        {
            store.SaveLast(Settings.ToSettings(), flushToDisk);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            AddLog($"Could not save the settings: {exception.Message}");
            ShowSettingsNotSaved(exception);
        }
    }

    /// <summary>The red notice about settings that could not be saved; null until it happens, and it is shown only that once.</summary>
    private NoticeItem? settingsNotSaved;

    private void ShowSettingsNotSaved(Exception error)
    {
        if (settingsNotSaved is not null)
        {
            return;
        }

        settingsNotSaved = new NoticeItem(ErrorText.Describe(error, "Could not save the settings", ErrorText.TryAgainOrChooseFolder), NoticeKind.Error);
        RunNotices.Insert(0, settingsNotSaved);
    }

    /// <summary>Shows a red notice on top of the ones on screen; the same sentence is not shown twice.</summary>
    private void ShowProblemNotice(string text)
    {
        if (!RunNotices.Any(notice => notice.Text == text))
        {
            RunNotices.Insert(0, new NoticeItem(text, NoticeKind.Error));
        }
    }

    // ----- Presets -----

    partial void OnSelectedPresetChanged(string? oldValue, string? newValue)
    {
        if (isChangingQuietly || newValue is null || newValue == BuiltInPresets.CustomPresetName)
        {
            return;
        }

        SavedPresetNote = "";
        // Settings the buyer changed by hand show as "Custom"; a preset replaces all of them, so ask first.
        bool hasOwnChanges = oldValue == BuiltInPresets.CustomPresetName;
        if (hasOwnChanges && !MayReplaceOwnSettings(newValue))
        {
            KeepCustomSelected();
            return;
        }

        ApplyPreset(newValue);
    }

    /// <summary>Asks "Replace your settings with ...?"; "Save mine first" saves them as a preset, and a cancelled save keeps them.</summary>
    private bool MayReplaceOwnSettings(string presetName)
    {
        ReplaceChoice choice = Dialogs.AskReplaceSettings(presetName);
        if (choice == ReplaceChoice.SaveFirst)
        {
            if (!TrySavePreset())
            {
                return false;
            }

            // Saving selected the saved preset; the one the buyer picked is selected again.
            RefreshPresetNames(presetName);
            return true;
        }

        return choice == ReplaceChoice.Replace;
    }

    /// <summary>Puts "Custom" back in the list. Done after the click has finished, or the list would keep showing the preset that was not applied.</summary>
    private void KeepCustomSelected()
    {
        System.Windows.Application.Current.Dispatcher.BeginInvoke(SelectCustom);
    }

    /// <summary>"Custom" in the list and in the settings together: the settings are saved, and the next start shows the name they hold.</summary>
    private void SelectCustom()
    {
        isChangingQuietly = true;
        SelectedPreset = BuiltInPresets.CustomPresetName;
        Settings.PresetName = BuiltInPresets.CustomPresetName;
        isChangingQuietly = false;
    }

    private void ApplyPreset(string presetName)
    {
        WizardSettings? presetSettings = CreatePresetSettings(presetName);
        if (presetSettings is null)
        {
            return;
        }

        var shown = Settings.ToSettings();
        shown.Output.OutputFolder = Settings.OutputFolder;
        shown.Run.ShowAllSettings = Settings.CurrentSettings.Run.ShowAllSettings;
        PersonalSettings.CarryIntoPreset(presetSettings, shown, Settings.CurrentSettings, presetName);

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
    private void SavePreset() => TrySavePreset();

    /// <summary>Asked by the name window before it closes, so Cancel leaves the typed name in it.</summary>
    private bool MayReplacePreset(string presetName)
    {
        string? replaced = PresetNameRules.SavedNameLike(userPresets.Keys, presetName);
        return replaced is null || Dialogs.Ask($"Replace the saved preset \"{replaced}\"?\n\n{Core.Editing.DeleteQuestions.SavedAlready("preset")}", "Replace");
    }

    /// <summary>Asks for a name and saves the current settings under it. False when nothing was saved.</summary>
    private bool TrySavePreset()
    {
        string? presetName = Dialogs.AskPresetName(SavedPresetNames, CheckPresetName, RenameSavedPreset, DeleteSavedPreset, MayReplacePreset);
        if (presetName is null)
        {
            return false;
        }

        // Capitals do not count, as in the other lists of saved things; the typed spelling is the one that stays.
        string? replaced = PresetNameRules.SavedNameLike(userPresets.Keys, presetName);
        try
        {
            store.SaveUserPreset(presetName, Settings.ToSettings());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Dialogs.ShowMessage(ErrorText.Describe(exception, "The preset could not be saved", ErrorText.TryAgainOrSupport));
            return false;
        }

        userPresets = LoadUserPresets();
        RefreshPresetNames(presetName);
        if (replaced != null && replaced != presetName)
        {
            FollowSavedPresetChange(replaced, presetName);
        }

        SavedPresetNote = $"Saved as \"{presetName}\".";
        return true;
    }

    private List<string> SavedPresetNames() => [.. userPresets.Keys.Order(Core.Library.ShownText.Order).Where(name => !BuiltInPresets.IsReservedName(name))];

    /// <summary>Rename for the "Save as preset" window. Returns "" when it worked, otherwise the problem in plain words.</summary>
    private string RenameSavedPreset(string oldName, string newName)
    {
        string problem = CheckPresetName(newName);
        string? taken = PresetNameRules.SavedNameLike(userPresets.Keys, newName);
        if (problem.Length == 0 && taken != null && taken != oldName)
        {
            problem = $"A saved preset named \"{newName}\" already exists. Choose another name.";
        }

        if (problem.Length > 0)
        {
            return problem;
        }

        string renameProblem = ChangeSavedPresets(() => store.RenameUserPreset(oldName, newName),
            SelectedPreset == oldName ? newName : SelectedPreset ?? BuiltInPresets.CustomPresetName);
        if (renameProblem.Length == 0)
        {
            FollowSavedPresetChange(oldName, newName);
        }

        return renameProblem;
    }

    /// <summary>Delete for the "Save as preset" window. The settings on screen stay as they are, and show as "Custom" if they were this preset.</summary>
    private string DeleteSavedPreset(string name)
    {
        string deleteProblem = ChangeSavedPresets(() => store.DeleteUserPreset(name), SelectedPreset ?? BuiltInPresets.CustomPresetName);
        if (deleteProblem.Length == 0)
        {
            FollowSavedPresetChange(name, null);
        }

        return deleteProblem;
    }

    private string ChangeSavedPresets(Func<bool> change, string presetToSelect)
    {
        try
        {
            if (!change())
            {
                return "That saved preset is not there any more.";
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ErrorText.Describe(exception, "The saved presets could not be changed", ErrorText.TryAgainOrSupport);
        }

        userPresets = LoadUserPresets();
        RefreshPresetNames(presetToSelect);
        SavedPresetNote = "";
        return "";
    }

    private static string CheckPresetName(string presetName)
    {
        if (presetName.Length == 0)
        {
            return "Type a name for the preset.";
        }

        bool isReservedName = BuiltInPresets.LooksReserved(presetName);
        if (isReservedName)
        {
            return "That name belongs to a built-in preset. Choose another name.";
        }

        return "";
    }

    /// <summary>Rebuilds the preset list (built-in, then saved) and selects the given one; a name not in the list means Custom, which only the button shows.</summary>
    private void RefreshPresetNames(string presetToSelect)
    {
        isChangingQuietly = true;
        var names = new List<string>(BuiltInPresets.Names);
        names.AddRange(userPresets.Keys.Order(Core.Library.ShownText.Order).Where(name => !BuiltInPresets.IsReservedName(name)));
        PresetItems.Clear();
        foreach (string name in names)
        {
            PresetItems.Add(DescribePreset(name));
        }

        string knownPreset = names.Contains(presetToSelect) ? presetToSelect : BuiltInPresets.CustomPresetName;
        SelectedPreset = knownPreset;
        Settings.PresetName = knownPreset;
        isChangingQuietly = false;
        // The same name can stand for new settings (saved again), so the description is read again either way.
        OnPropertyChanged(nameof(SelectedPresetDescription));
        MarkCurrentPresetChip();
    }

    /// <summary>A saved preset is described by its main choices, so two saved presets can be told apart.</summary>
    private PresetInfo DescribePreset(string name)
    {
        PresetInfo info = PresetGuide.Describe(name);
        bool isSaved = !BuiltInPresets.IsReservedName(name) && userPresets.ContainsKey(name);
        return isSaved ? info with { Description = PresetSummary.Of(userPresets[name]) } : info;
    }

    // ----- Settings changes and checks -----

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        // A text worked out from the settings, not a setting: the change it came from is checked already.
        if (eventArgs.PropertyName == nameof(SettingsViewModel.FileNameExample))
        {
            return;
        }

        if (SettingsViewModel.IsLookProperty(eventArgs.PropertyName))
        {
            AppLook.Apply(Settings.CurrentSettings.Look);
            // Saved at once, so a look the person chose is not lost if the app ends unexpectedly.
            SaveLastSettings();
        }

        if (string.IsNullOrEmpty(eventArgs.PropertyName) || eventArgs.PropertyName == nameof(SettingsViewModel.DragGapBars))
        {
            // The prepared drag list has the old gap (an empty name means every setting changed, as a preset does).
            SetSelectedRows(selectedRows);
        }

        // Also for a preset that replaces the settings quietly: the results on screen are from the earlier ones.
        MarkResultsStale(eventArgs.PropertyName);
        RefreshResultsFolderButtons();
        if (isChangingQuietly)
        {
            return;
        }

        bool isKeptPaper = eventArgs.PropertyName == nameof(SettingsViewModel.SheetPaper) && PersonalSettings.PaperChangeKeepsPreset(SelectedPreset);
        if (!IsKeptAcrossPresets(eventArgs.PropertyName) && !isKeptPaper)
        {
            MarkAsCustom();
            SavedPresetNote = "";
        }

        TouchFolderField(eventArgs.PropertyName);
        if (eventArgs.PropertyName == nameof(SettingsViewModel.InputFolder))
        {
            droppedFoldersNote = "";
            FillInSaveFolder();
            Audio.SongsFolderChanged();
        }

        CheckSettings();
    }

    private void TouchFolderField(string? propertyName)
    {
        if (propertyName == nameof(SettingsViewModel.InputFolder))
        {
            touchedFields.Add(InputFolderField);
        }
        else if (propertyName == nameof(SettingsViewModel.OutputFolder) && !isFillingInSaveFolder)
        {
            touchedFields.Add(OutputFolderField);
        }
    }

    private void OnOwnPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(IsRunning))
        {
            if (IsRunning)
            {
                Settings.Songs.StopReading();
            }

            AskFoldersAgain();
        }

        if (eventArgs.PropertyName == nameof(SelectedPreset))
        {
            MarkCurrentPresetChip();
            ResetToPresetCommand.NotifyCanExecuteChanged();
            OnPropertyChanged(nameof(ResetToPresetHint));
        }
    }

    partial void OnSelectedSettingsTabChanged(int value)
    {
        Settings.Songs.ShowPage(IsSettingsOpen ? value : -1);
        if (IsSettingsOpen && value == SettingsPages.MidiInput)
        {
            Midi.LookAgain();
        }

        if (IsSettingsOpen && value == SettingsPages.Sound)
        {
            SoundPage.ShowChoice();
        }

        if (IsSettingsOpen && value == SettingsPages.EditorKeys)
        {
            EditorKeyList.ShowRows();
        }

        CheckSettings();
    }

    /// <summary>
    /// Folders, key choices and the person's own settings are kept when presets change, so changing them does not make the preset "Custom".
    /// This list takes in SettingsViewModel.IsLookProperty and IsPersonalProperty. What a chosen preset carries over is
    /// PersonalSettings.CopyInto; what keeps the results from being out of date is PersonalSettings.DoesNotChangeRunOutput.
    /// </summary>
    private static bool IsKeptAcrossPresets(string? propertyName) =>
        propertyName == nameof(SettingsViewModel.InputFolder) || propertyName == nameof(SettingsViewModel.OutputFolder)
        || propertyName == nameof(SettingsViewModel.KeyChoices)
        || propertyName == nameof(SettingsViewModel.FileNameExample) || SettingsViewModel.IsLookProperty(propertyName)
        || SettingsViewModel.IsPersonalProperty(propertyName);

    private void MarkAsCustom()
    {
        if (SelectedPreset == BuiltInPresets.CustomPresetName)
        {
            return;
        }

        // "Reset to the preset" in All settings goes back to the preset the changes were made on.
        Settings.CurrentSettings.PresetBeforeCustom = SelectedPreset ?? "";
        SelectCustom();
    }

    private void CheckSettings()
    {
        WizardSettings current = Settings.ToSettings();
        // The disk is asked in the background (a network drive that is away takes seconds); the answer calls this again.
        _ = folders.AskAsync(current, ShowNewFolderAnswer);
        FolderAnswer? folderAnswer = folders.AnswerFor(current);
        List<SettingsProblem> problems = WithUnreadableNumbers(SettingsValidator.Validate(current, folderAnswer?.Problems ?? []));
        // An empty folder box nobody has touched is a to-do, not a mistake: no red text, though Preview and Process still wait.
        List<SettingsProblem> shownProblems = problems.Where(problem => !IsStillToDo(problem)).ToList();
        Errors = new FieldErrors(shownProblems);
        HasFineTuningProblem = shownProblems.Any(problem => IsFineTuningField(problem.Field));
        Settings.ShowOperationErrors(shownProblems);
        // Each problem is shown once: next to its field, or in the list when its field is not on screen.
        List<SettingsProblem> listedProblems = shownProblems.Where(problem => !IsOnScreen(problem.Field)).ToList();
        Problems.Clear();
        foreach (SettingsProblem problem in listedProblems)
        {
            Problems.Add(problem.Message);
        }

        HasListedProblems = listedProblems.Count > 0;
        List<SettingsProblem> stoppingProblems = problems.Where(problem => problem.StopsRun).ToList();
        if (folderAnswer is null)
        {
            // Preview and Process wait for the answer; no red line shows under a box for this.
            // An empty songs folder box is not looked for.
            string waiting = current.Input.InputFolder.Length == 0 ? ChooseSongsCaption : FolderState.LookingText;
            stoppingProblems.Insert(0, new SettingsProblem(InputFolderField, waiting));
        }

        // The message is set first: the buttons ask for it as soon as HasProblems changes.
        firstProblemMessage = stoppingProblems.Count > 0 ? stoppingProblems[0].Message : "";
        firstProblemField = stoppingProblems.Count > 0 ? stoppingProblems[0].Field : "";
        HasProblems = stoppingProblems.Count > 0;
        OnPropertyChanged(nameof(PreviewButtonHint));
        OnPropertyChanged(nameof(ProcessButtonHint));
        OnPropertyChanged(nameof(WatchButtonHint));
        RefreshResultsFolderButtons();
        ProblemsAreHidden = !IsSettingsOpen && listedProblems.Count > 0;
        if (folderAnswer is not null)
        {
            SaveFolderExists = folderAnswer.SaveFolderExists;
        }

        ShowStepStates(current, stoppingProblems);
        CountSongs(current);
    }

    /// <summary>
    /// True when the field's own red line is on screen: a front page field while the cards show (and on the Songs and files page,
    /// which holds the same folders), a settings field while its page is open.
    /// </summary>
    private bool IsOnScreen(string field) =>
        FrontPageFields.Contains(field)
            ? !IsSettingsOpen || SelectedSettingsTab == SettingsPages.SongsAndFiles
            : IsSettingsOpen && TabOf(field) == SelectedSettingsTab && (IsFineTuningOpen || !IsFineTuningField(field));

    private static bool IsFineTuningField(string field) => field is "Split.MinimumBarsPerPart" or "Split.MaximumBarsPerPart";

    private bool IsStillToDo(SettingsProblem problem) => problem.IsMissingInput && !IsTouched(problem.Field);

    private bool IsTouched(string field) =>
        touchedFields.Contains(field)
        || Settings.Operations.Where((row, index) => SettingsProblem.OperationField(index) == field).Any(row => row.IsTouched);

    /// <summary>The settings page (see SettingsPages) that shows the field's own red line; -1 when no page does.</summary>
    private static int TabOf(string field) => SettingFieldPages.Of(field);

    // ----- Folders -----

    [RelayCommand]
    private void BrowseInputFolder()
    {
        string? folder = Dialogs.PickFolder("Choose the folder with your songs", FolderPaths.Clean(Settings.InputFolder));
        if (folder is not null)
        {
            Settings.InputFolder = folder;
            _ = FollowMovedSongs();
        }
    }

    [RelayCommand]
    private void BrowseOutputFolder()
    {
        string? folder = Dialogs.PickFolder("Choose where the new files go", FolderPaths.Clean(Settings.OutputFolder));
        if (folder is not null)
        {
            Settings.OutputFolder = folder;
        }
    }

    [RelayCommand(CanExecute = nameof(SaveFolderExists))]
    private void OpenOutputFolder()
    {
        string folder = FolderPaths.Clean(Settings.OutputFolder);
        if (!Directory.Exists(folder))
        {
            // The folder went away after the buttons last looked.
            folders.SaveFolderIsGone();
            SaveFolderExists = false;
            AddLog("The save folder does not exist.");
            ShowProblemNotice("The save folder does not exist.");
            return;
        }

        string problem = Dialogs.OpenFolder(folder, "the save folder");
        if (problem.Length > 0)
        {
            AddLog(problem);
            ShowProblemNotice(problem);
        }
    }

    private bool CanCleanOutputFolder() => IsIdle && SaveFolderExists;

    [RelayCommand(CanExecute = nameof(CanCleanOutputFolder))]
    private async Task CleanOutputFolderAsync()
    {
        try
        {
            await AskAndCleanOutputFolderAsync();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            AddLog($"Could not clean everything (a file may be open in another program, or a folder may be locked): {error.Message}");
            ShowProblemNotice(ErrorText.Describe(error, "Could not clean everything", ErrorText.TryAgainOrSupport));
        }
    }

    private async Task AskAndCleanOutputFolderAsync()
    {
        CleanPlan? plan = await CountResultsAsync(FolderPaths.Clean(Settings.OutputFolder), FolderPaths.Clean(Settings.InputFolder));
        if (plan == null)
        {
            return;
        }

        if (plan.Problem.Length > 0)
        {
            Dialogs.ShowMessage(plan.Problem);
            return;
        }

        if (plan.Files.Count == 0 && !plan.HasReports)
        {
            string kept = plan.LeftText().Length > 0 ? $"\n\n{plan.LeftText()}" : "";
            Dialogs.ShowMessage($"There are no results to delete in the save folder.{kept}");
            return;
        }

        if (!Dialogs.Ask(plan.Question(), plan.ActionText(), removesFiles: true))
        {
            return;
        }

        StopPlaying("");
        await MoveResultsAsync(plan);
        AskFoldersAgain();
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

    private void ShowSettingsLoadProblem()
    {
        if (store.LoadProblem.Length == 0)
        {
            return;
        }

        SetRunNotices([new NoticeItem(store.LoadProblem, NoticeKind.Error)]);
        AddLog(store.LoadProblem);
    }

    /// <summary>Said at the start only, after the settings and the presets were read.</summary>
    private void ShowSettingsResetNotice()
    {
        string text = store.ResetNotice;
        if (text.Length == 0)
        {
            return;
        }

        RunNotices.Add(new NoticeItem(text, NoticeKind.Warning, "Show settings folder", ShowSettingsFolderCommand));
        AddLog(text);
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
