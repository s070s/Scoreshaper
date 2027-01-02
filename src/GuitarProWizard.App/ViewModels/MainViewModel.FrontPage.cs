using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>How a numbered step circle on the front page looks: not yet, the step to do now, or done (a green check).</summary>
public enum StepState { Waiting, Active, Done }

/// <summary>The areas of the left rail.</summary>
public enum AppArea { Start, Editor, Audio }

/// <summary>The front page: the three step cards, the save folder that fills itself in, the preset search, the song count and the "All settings" view.</summary>
public sealed partial class MainViewModel
{
    // ----- All settings (the gear) -----

    /// <summary>True while the All settings page is shown instead of the three step cards.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSteps))]
    [NotifyPropertyChangedFor(nameof(ShowStartArea))]
    [NotifyPropertyChangedFor(nameof(ShowEditorArea))]
    [NotifyPropertyChangedFor(nameof(ShowAudioArea))]
    [NotifyPropertyChangedFor(nameof(ShowEditorTip))]
    [NotifyPropertyChangedFor(nameof(ShowAudioTip))]
    private bool isSettingsOpen;

    public bool ShowSteps => !IsSettingsOpen;

    // ----- The left rail: the area on show -----

    /// <summary>The area the rail has chosen. Each area keeps its state while another one shows (they are hidden, not rebuilt).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStartArea))]
    [NotifyPropertyChangedFor(nameof(ShowEditorArea))]
    [NotifyPropertyChangedFor(nameof(IsStartSelected))]
    [NotifyPropertyChangedFor(nameof(IsEditorSelected))]
    [NotifyPropertyChangedFor(nameof(ShowAudioArea))]
    [NotifyPropertyChangedFor(nameof(IsAudioSelected))]
    [NotifyPropertyChangedFor(nameof(ShowAudioTip))]
    [NotifyPropertyChangedFor(nameof(ShowEditorTip))]
    private AppArea selectedArea = AppArea.Start;

    public bool ShowStartArea => ShowSteps && SelectedArea == AppArea.Start;

    public bool ShowEditorArea => ShowSteps && SelectedArea == AppArea.Editor;

    public bool ShowAudioArea => ShowSteps && SelectedArea == AppArea.Audio;

    /// <summary>The rail items are radio buttons: only a check selects the area, the uncheck of the other item changes nothing.</summary>
    public bool IsStartSelected
    {
        get => SelectedArea == AppArea.Start;
        set => SelectAreaIfChecked(value, AppArea.Start);
    }

    public bool IsEditorSelected
    {
        get => SelectedArea == AppArea.Editor;
        set => SelectAreaIfChecked(value, AppArea.Editor);
    }

    public bool IsAudioSelected
    {
        get => SelectedArea == AppArea.Audio;
        set => SelectAreaIfChecked(value, AppArea.Audio);
    }

    private void SelectAreaIfChecked(bool isChecked, AppArea area)
    {
        if (!isChecked)
        {
            return;
        }

        if (!CanLeaveEditorFor(area))
        {
            // The radio button already shows the new item as checked: put the rail back once this click is done.
            Application.Current.Dispatcher.BeginInvoke(() =>
            {
                OnPropertyChanged(nameof(IsStartSelected));
                OnPropertyChanged(nameof(IsEditorSelected));
                OnPropertyChanged(nameof(IsAudioSelected));
            });
            return;
        }

        SelectedArea = area;
    }

    /// <summary>A change of page keeps the song open, so it asks nothing; a running recording ends first.</summary>
    private bool CanLeaveEditorFor(AppArea area) => area == AppArea.Editor || SelectedArea != AppArea.Editor || Editor.ConfirmLeave(EditorLeaving.PageChange);

    /// <summary>The Editor area: the open song and how it is shown.</summary>
    public EditorViewModel Editor { get; }

    /// <summary>Ctrl+1. Also leaves All settings, which covers the rail.</summary>
    [RelayCommand]
    private void SelectStart() => ShowArea(AppArea.Start);

    /// <summary>Ctrl+2.</summary>
    [RelayCommand]
    private void SelectEditor() => ShowArea(AppArea.Editor);

    /// <summary>Ctrl+3.</summary>
    [RelayCommand]
    private void SelectAudio() => ShowArea(AppArea.Audio);

    /// <summary>The MIDI input page of All settings: the connected MIDI keyboards.</summary>
    public MidiInputViewModel Midi { get; }

    /// <summary>The Sound page of All settings: Windows' sound or ScoreShaper's, and the sound bank.</summary>
    public SoundViewModel SoundPage { get; }

    /// <summary>The Editor keys page of All settings: every score action with its key, to change or reset.</summary>
    public EditorKeysViewModel EditorKeyList { get; }

    /// <summary>The Audio area: the stage list, or the screen for a missing add-on.</summary>
    public AudioViewModel Audio { get; }

    /// <summary>Ctrl+O from another area: the Editor shows and asks for a file. While it is on show, its own key list decides what Ctrl+O does.</summary>
    [RelayCommand]
    private void OpenSongInEditor()
    {
        if (ShowEditorArea)
        {
            return;
        }

        ShowArea(AppArea.Editor);
        Editor.OpenSongCommand.Execute(null);
    }

    /// <summary>A link of the Compare list: the Editor shows, in front of the list it was clicked in.</summary>
    private void ShowEditorInFront()
    {
        ShowArea(AppArea.Editor);
        if (Application.Current.MainWindow is not { } window)
        {
            return;
        }

        if (window.WindowState == WindowState.Minimized)
        {
            SystemCommands.RestoreWindow(window);
        }

        window.Activate();
    }

    /// <summary>Shows the Editor with this song open (the Audio area's Check the notes).</summary>
    private void OpenSongInEditorArea(string path) => OpenSongInEditorArea(path, null);

    /// <summary>The same; <paramref name="whenShown"/> runs once the song is in the Editor, never when it did not open.</summary>
    private void OpenSongInEditorArea(string path, Action? whenShown)
    {
        ShowArea(AppArea.Editor);
        Editor.OpenPathThen(path, whenShown);
    }

    /// <summary>
    /// At the start: asks about the backup copies a crash left behind; a restored song is shown in the Editor. With no song restored, Reopen last song
    /// (when on) opens the last song if its file is still there.
    /// </summary>
    public void OfferBackups()
    {
        if (Editor.OfferLeftOverBackups())
        {
            ShowArea(AppArea.Editor);
            return;
        }

        // The line about a finished save is read in the Editor.
        if (Editor.CutSaveLine.Length > 0)
        {
            ShowArea(AppArea.Editor);
        }

        string? lastSong = RecentSongs.SongToReopen(Settings.CurrentSettings.Editor);
        if (lastSong is not null)
        {
            ShowArea(AppArea.Editor);
            Editor.OpenLastSong(lastSong);
        }
    }

    private void ShowArea(AppArea area)
    {
        if (!CanLeaveEditorFor(area))
        {
            return;
        }

        IsChoosingArea = true;
        IsSettingsOpen = false;
        IsChoosingArea = false;
        SelectedArea = area;
    }

    /// <summary>True while All settings closes because an area was chosen: that area looks after its own keyboard.</summary>
    public bool IsChoosingArea { get; private set; }

    // ----- The teaching tip at the Editor rail item -----

    private const string EditorRailTip = "editor-rail";

    /// <summary>The tip shows until Got it; it is saved with the settings, so it never comes back.</summary>
    public bool ShowEditorTip => ShowStartArea && !Settings.CurrentSettings.HasSeenTip(EditorRailTip);

    [RelayCommand]
    private void DismissEditorTip()
    {
        Settings.CurrentSettings.MarkTipSeen(EditorRailTip);
        OnPropertyChanged(nameof(ShowEditorTip));
        SaveLastSettings();
    }

    private const string AudioRailTip = "audio-rail";

    /// <summary>Shows once, on the Audio area when the musician goes there (never at the same time as the Editor tip, which shows on the front page).</summary>
    public bool ShowAudioTip => ShowAudioArea && !Settings.CurrentSettings.HasSeenTip(AudioRailTip);

    [RelayCommand]
    private void DismissAudioTip()
    {
        Settings.CurrentSettings.MarkTipSeen(AudioRailTip);
        OnPropertyChanged(nameof(ShowAudioTip));
        SaveLastSettings();
    }

    [RelayCommand]
    private void ToggleSettings() => IsSettingsOpen = !IsSettingsOpen;

    [RelayCommand]
    private void CloseSettings() => IsSettingsOpen = false;

    partial void OnIsSettingsOpenChanged(bool value)
    {
        Settings.Songs.ShowPage(value ? SelectedSettingsTab : -1);
        OnPropertyChanged(nameof(AnalysisStoreText));
        CheckSettings();
        StopSoundOffTheStartPage();
    }

    /// <summary>The results' sound has its controls on the Start page only.</summary>
    private void StopSoundOffTheStartPage()
    {
        if (AreaSound.StopsResultsSound(ShowStartArea, PlayingRow is not null))
        {
            StopPlaying("");
        }
    }

    /// <summary>A link on one page that points to another (Notation to Output); the parameter is the page number.</summary>
    [RelayCommand]
    private void ShowSettingsPage(string page) => SelectedSettingsTab = int.Parse(page, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The preset "Reset to the preset" goes back to; null when there is none or it was deleted since.</summary>
    private string? PresetToResetTo
    {
        get
        {
            // The one the settings were made from is kept with them, so it is known after a restart too.
            string? name = SelectedPreset != BuiltInPresets.CustomPresetName ? SelectedPreset : Settings.CurrentSettings.PresetBeforeCustom;
            return name is not null && PresetExists(name) ? name : null;
        }
    }

    private bool PresetExists(string name) => BuiltInPresets.Exists(name) || userPresets.ContainsKey(name);

    /// <summary>A saved preset was renamed or deleted: the preset to go back to follows the new name, or is forgotten.</summary>
    private void FollowSavedPresetChange(string oldName, string? newName)
    {
        if (Settings.CurrentSettings.PresetBeforeCustom == oldName)
        {
            Settings.CurrentSettings.PresetBeforeCustom = newName ?? "";
        }

        OnPropertyChanged(nameof(ResetToPresetHint));
        ResetToPresetCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Why "Reset to the preset" is greyed, or the name of the preset it goes back to.</summary>
    public string ResetToPresetHint => RunInfoTexts.ResetToPresetHint(PresetToResetTo, IsIdle);

    private bool CanResetToPreset() => PresetToResetTo is not null && IsIdle;

    [RelayCommand(CanExecute = nameof(CanResetToPreset))]
    private void ResetToPreset()
    {
        string? name = PresetToResetTo;
        if (name is null || !Dialogs.Ask($"Put back the settings of \"{name}\"? Your changes to the settings are lost.", "Reset"))
        {
            return;
        }

        isChangingQuietly = true;
        SelectedPreset = name;
        isChangingQuietly = false;
        ApplyPreset(name);
        OnPropertyChanged(nameof(ResetToPresetHint));
    }

    // ----- The save folder fills itself in -----

    /// <summary>The songs folder as it was before the last change, to tell whether the save folder is still the default made from it.</summary>
    private string lastSongsFolder;

    private bool isFillingInSaveFolder;

    /// <summary>The save folder follows the songs folder while it is empty or the default; a folder the buyer chose stays.</summary>
    private void FillInSaveFolder()
    {
        string saveFolder = DefaultSaveFolder.AfterSongsFolderChange(lastSongsFolder, Settings.InputFolder, Settings.OutputFolder);
        lastSongsFolder = Settings.InputFolder;
        if (saveFolder == Settings.OutputFolder)
        {
            return;
        }

        isFillingInSaveFolder = true;
        Settings.OutputFolder = saveFolder;
        isFillingInSaveFolder = false;
    }

    // ----- What is kept for songs follows them to a new songs folder -----

    /// <summary>The last songs folder that was chosen and there; a half-typed path never takes its place.</summary>
    private string lastGoodSongsFolder;

    /// <summary>
    /// Called when a songs folder was chosen: picked, dropped, or its box was left. Parts, colours, ranges, audio, views and
    /// pins of songs that are in the new folder under the same path follow them.
    /// </summary>
    public async Task FollowMovedSongs()
    {
        string oldFolder = FolderPaths.Clean(lastGoodSongsFolder);
        string newFolder = FolderPaths.Clean(Settings.InputFolder);
        if (!Path.IsPathFullyQualified(newFolder) || string.Equals(oldFolder, newFolder, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var editor = Settings.CurrentSettings.Editor;
        var pinnedAndRecent = editor.PinnedSongs.Concat(editor.RecentSongs).ToList();
        var viewed = editor.SongViews.Select(view => view.Path).ToList();
        var moved = await Task.Run(() => FollowOnDisk(oldFolder, newFolder, pinnedAndRecent, viewed));
        if (moved is null)
        {
            return;
        }

        lastGoodSongsFolder = newFolder;
        moved.ApplyTo(Settings.CurrentSettings.Editor);
        SaveLastSettings();
        Editor.Files.ShowRecent();
    }

    /// <summary>Null when the new folder is not there. Looks only at the songs the lists hold, never through the library.</summary>
    private static MovedListEntries? FollowOnDisk(
        string oldFolder, string newFolder, IReadOnlyList<string> pinnedAndRecent, IReadOnlyList<string> viewed)
    {
        if (!Directory.Exists(newFolder))
        {
            return null;
        }

        if (!Path.IsPathFullyQualified(oldFolder))
        {
            return new MovedListEntries(new Dictionary<string, string>(), [], false);
        }

        var move = FolderMove.Between(oldFolder, newFolder);
        MovedSongs.OfTheApp.Follow(move);
        return MovedListEntries.Find(move, pinnedAndRecent, viewed);
    }

    /// <summary>A save folder box left empty gets the default made from the songs folder again; with no songs folder it stays empty.</summary>
    public void FillInEmptySaveFolder()
    {
        string saveFolder = DefaultSaveFolder.For(Settings.InputFolder);
        if (FolderPaths.Clean(Settings.OutputFolder).Length > 0 || saveFolder.Length == 0)
        {
            return;
        }

        isFillingInSaveFolder = true;
        Settings.OutputFolder = saveFolder;
        isFillingInSaveFolder = false;
    }

    /// <summary>Said first in the song count line after several folders were dropped on the songs card; empty after any other change of the songs folder.</summary>
    private string droppedFoldersNote = "";

    /// <summary>The folder a drop stands for becomes the songs folder; <paramref name="note"/> (<see cref="DroppedSongsFolder"/>) is said in the count line.</summary>
    public void UseDroppedFolder(string folder, string note)
    {
        bool isSameFolder = string.Equals(Settings.InputFolder, folder, StringComparison.OrdinalIgnoreCase);
        Settings.InputFolder = folder;
        _ = FollowMovedSongs();
        droppedFoldersNote = note;
        if (isSameFolder)
        {
            CountSongsAgain();
        }
    }

    /// <summary>A drop that gives no songs folder: the folder stays, and the sentence stands in the line under the box.</summary>
    public void SayDropNotTaken(string sentence)
    {
        SongCountText = sentence;
        SongCountShortText = sentence;
    }

    // ----- The three steps -----

    [ObservableProperty]
    private StepState songsStep = StepState.Active;

    [ObservableProperty]
    private StepState presetStep = StepState.Waiting;

    [ObservableProperty]
    private StepState saveStep = StepState.Waiting;

    /// <summary>The line in the action bar: the step to do, why the buttons wait, or what the two buttons do.</summary>
    [ObservableProperty]
    private string actionBarCaption = ChooseSongsCaption;

    public bool HasSongsFolder => FolderPaths.Clean(Settings.InputFolder).Length > 0;

    public bool HasNoSongsFolder => !HasSongsFolder;

    /// <summary>True while the keyboard is in the box of step 1 or its Change button: the box then stays, also when it is emptied.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSongsFolderBox), nameof(ShowsSongsFolderButton))]
    private bool isSongsFolderInUse;

    public bool ShowsSongsFolderBox => FolderPaths.ShowsBox(Settings.InputFolder, IsSongsFolderInUse);

    public bool ShowsSongsFolderButton => !ShowsSongsFolderBox;

    private const string ChooseSongsCaption = "Step 1 of 3: choose your songs.";
    private const string ReadyCaption = "Preview shows the plan and writes nothing. Process makes the files.";

    private bool songsFolderIsFine;
    private bool saveFolderIsFine;
    private bool isReadyToRun;

    /// <summary>"Process takes about 2 minutes for 40 songs on this PC" in the action bar while Preview and Process are ready; "" otherwise.</summary>
    [ObservableProperty]
    private string expectedTimeText = "";

    /// <summary>The sizes of the songs the last look found, in the order of their names; empty while not known or for a very large folder.</summary>
    private long[] songSizes = [];

    /// <summary>The songs of the folder a Process run of the Demo can make; null in the full version.</summary>
    private int? demoSongsFound;

    /// <summary>
    /// Song work per second measured by a finished run, for the settings it ran with (<see cref="PersonalSettings.SpeedKey"/>): a split into
    /// 1-beat parts is slower than a whole-song copy, so one speed does not fit all.
    /// </summary>
    private readonly Dictionary<string, double> workPerSecondBySettings = [];

    private void ShowExpectedTime()
    {
        bool canSay = isReadyToRun && !IsRunning && !IsWatching && songsFound > 0;
        ExpectedTimeText = canSay ? ExpectedTimeOfTheSettings() : "";
    }

    /// <summary>With the measured speed of these settings, or with the assumed speed of a PC, said as a guess.</summary>
    private string ExpectedTimeOfTheSettings()
    {
        bool isMeasured = workPerSecondBySettings.TryGetValue(PersonalSettings.SpeedKey(Settings.ToSettings()), out double measured);
        double workPerSecond = isMeasured ? measured : RunInfoTexts.DefaultWorkPerSecond;
        return RunInfoTexts.ExpectedLine(songSizes, workPerSecond, demoSongsFound, isMeasured);
    }

    /// <summary>How many songs the last look found; -1 while it is not known yet.</summary>
    private int songsFound = -1;

    private void ShowStepStates(WizardSettings current, List<SettingsProblem> problems)
    {
        FolderAnswer? folderAnswer = folders.AnswerFor(current);
        songsFolderIsFine = folderAnswer is { SongsFolderExists: true }
            && !problems.Any(problem => problem.Field is InputFolderField or "Input.FileTypes");
        saveFolderIsFine = current.Output.OutputFolder.Length > 0 && !problems.Any(problem => problem.Field == OutputFolderField);
        ShowStepCircles();
        OnPropertyChanged(nameof(HasSongsFolder));
        OnPropertyChanged(nameof(HasNoSongsFolder));
        OnPropertyChanged(nameof(ShowsSongsFolderBox));
        OnPropertyChanged(nameof(ShowsSongsFolderButton));
        string notReady = folderAnswer is null ? FolderState.LookingText : $"Not ready yet: {problems.FirstOrDefault()?.Message}";
        ActionBarCaption = problems.Count == 0 ? ReadyCaption : HasSongsFolder ? notReady : ChooseSongsCaption;
        isReadyToRun = problems.Count == 0;
        ShowExpectedTime();
    }

    /// <summary>The first step is done when the folder is fine and the look did not find it empty.</summary>
    private void ShowStepCircles()
    {
        bool songsAreDone = songsFolderIsFine && songsFound != 0;
        SongsStep = songsAreDone ? StepState.Done : StepState.Active;
        PresetStep = songsAreDone ? StepState.Done : StepState.Waiting;
        SaveStep = !songsAreDone ? StepState.Waiting : saveFolderIsFine ? StepState.Done : StepState.Active;
    }

    // ----- The song count under the songs folder -----

    /// <summary>"12 songs found", or the one plain sentence for a folder with no song; "" when there is no folder to look in.</summary>
    [ObservableProperty]
    private string songCountText = "";

    /// <summary>The short form for the one-line cards: "12 songs found", "No songs found", or "" when there is nothing to say.</summary>
    [ObservableProperty]
    private string songCountShortText = "";

    /// <summary>The look stops here: a whole drive of songs would take a long time to count, and the number would mean little.</summary>
    private const int MostSongsCounted = 10_000;

    /// <summary>"Reads Guitar Pro, MIDI and MusicXML", the header of the file types list.</summary>
    [ObservableProperty]
    private string fileTypesSummary = "";

    private static readonly TimeSpan SongCountDelay = TimeSpan.FromMilliseconds(300);

    private CancellationTokenSource? songCounting;
    private string songCountKey = "";

    /// <summary>Looks for songs again when the folder, subfolders or file types changed; the look waits a moment, so typing a path does not scan on every key.</summary>
    private void CountSongs(WizardSettings current)
    {
        string kinds = NoSongsNotice.KindsText(current.Input);
        FileTypesSummary = kinds.Length > 0 ? $"Reads {kinds}" : "Reads no file type";

        FolderAnswer? folderAnswer = folders.AnswerFor(current);
        string key = $"{current.Input.InputFolder}|{current.Input.IncludeSubfolders}|{string.Join(',', current.Input.FileTypes)}|{current.Output.OutputFolder}|{folderAnswer?.SongsFolderExists}";
        if (key == songCountKey)
        {
            return;
        }

        songCountKey = key;
        songsFound = -1;
        songSizes = [];
        ShowExpectedTime();
        songCounting?.Cancel();
        songCounting = null;
        if (folderAnswer is not { SongsFolderExists: true })
        {
            SongCountText = folderAnswer is null && HasSongsFolder ? FolderState.LookingText : "";
            SongCountShortText = SongCountText;
            return;
        }

        FolderPaths.CleanFolders(current);
        songCounting = new CancellationTokenSource();
        SongCountText = "Looking for songs…";
        SongCountShortText = SongCountText;
        _ = CountSongsAsync(current.Input, current.Output.OutputFolder, songCounting.Token);
    }

    /// <summary>
    /// The Start page is on show again: songs may have come into the songs folder meanwhile (a song made from audio, a new song, a copy),
    /// so they are counted again. The count on show stays until the new one is ready.
    /// </summary>
    partial void OnSelectedAreaChanged(AppArea value)
    {
        // The Editor's song pauses by itself when its page is hidden (EditorView).
        StopSoundOffTheStartPage();

        if (value == AppArea.Start)
        {
            LookAtFoldersAgain();
            ShowDemoPlaces();
            ShowPreviewAgainWhenItsFileChanged();
        }
    }

    private readonly FolderState folders = new();

    /// <summary>The window is the active one again: folders and songs may have come or gone outside the app meanwhile.</summary>
    public void WindowActivated()
    {
        LookAtFoldersAgain();
        ShowDemoPlaces();
        if (SelectedArea == AppArea.Editor)
        {
            Editor.Files.ReadAgainOnReturn();
        }
    }

    private void LookAtFoldersAgain()
    {
        if (SelectedArea != AppArea.Start || IsRunning || IsWatching)
        {
            return;
        }

        AskFoldersAgain();
        if (folders.MayCountAgain())
        {
            CountSongsAgain();
        }
    }

    private void AskFoldersAgain() => _ = folders.AskAgainAsync(Settings.ToSettings(), ShowNewFolderAnswer);

    /// <summary>A folder came or went: the settings are checked and the songs counted again.</summary>
    private void ShowNewFolderAnswer()
    {
        songCountKey = "";
        CheckSettings();
    }

    private void CountSongsAgain()
    {
        WizardSettings current = Settings.ToSettings();
        FolderPaths.CleanFolders(current);
        if (songCountKey.Length == 0 || folders.AnswerFor(current) is not { SongsFolderExists: true })
        {
            return;
        }

        songCounting?.Cancel();
        songCounting = new CancellationTokenSource();
        _ = CountSongsAsync(current.Input, current.Output.OutputFolder, songCounting.Token);
    }

    private async Task CountSongsAsync(InputSettings input, string saveFolder, CancellationToken stop)
    {
        try
        {
            await Task.Delay(SongCountDelay, stop);
            (int songs, string text, string shortText, long[] sizes, int? demoSongs) = await Task.Run(() => LookForSongs(input, saveFolder, stop), stop);
            if (!stop.IsCancellationRequested)
            {
                songsFound = songs;
                songSizes = sizes;
                demoSongsFound = demoSongs;
                PerfLog.StartupMark("song count ready");
                SongCountText = droppedFoldersNote + text;
                SongCountShortText = shortText;
                ShowStepCircles();
                ShowExpectedTime();
                if (songs > 0)
                {
                    MarkStarted(GetStartedStep.ChooseFolder);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // A newer look took over.
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // A folder that cannot be read has no count; Preview and Process say what is wrong.
            SongCountText = "";
            SongCountShortText = "";
        }
    }

    private (int Songs, string Text, string ShortText, long[] Sizes, int? DemoSongs) LookForSongs(InputSettings input, string saveFolder, CancellationToken stop)
    {
        var notRead = new SkippedFiles();
        var unopened = new List<string>();
        List<string> files = SourceScanner.Scan(input, saveFolder, unopened, notRead, MostSongsCounted + 1, stop);
        int songs = files.Count;
        if (unopened.Contains(input.InputFolder))
        {
            return (0, NoSongsNotice.FolderNotOpened, NoSongsNotice.FolderNotOpened, [], null);
        }

        if (songs == 0)
        {
            string none = NoSongsNotice.ForStartPage(input, notRead);
            return (0, NoSongsNotice.WithUnopenedFolders(none, unopened.Count), "No songs found", [], null);
        }

        if (songs > MostSongsCounted)
        {
            string many = "More than 10,000 songs found";
            return (songs, NoSongsNotice.WithUnopenedFolders(many, unopened.Count), many, [], null);
        }

        string found = $"{Counts.Of(songs, "song")} found";
        long[] sizes = files.Order(Core.Library.ShownText.Order).Select(SizeOf).ToArray();
        string countText = NoSongsNotice.WithUnopenedFolders(found, unopened.Count);
        if (notRead.MadeByScoreShaperText.Length > 0)
        {
            countText = $"{countText.TrimEnd('.')}. {notRead.MadeByScoreShaperText}";
        }

        return (songs, countText, found, sizes, DemoSongsOf(files));
    }

    /// <summary>The size of a song file; a file that cannot be read counts as the smallest size, since the look must not fail for it.</summary>
    private static long SizeOf(string file)
    {
        try
        {
            return new FileInfo(file).Length;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return 1;
        }
    }

    // ----- The preset list with its search box and quick choices -----

    public ObservableCollection<PresetChip> PresetChips { get; } = [.. PresetGuide.QuickChoices.Select(choice => new PresetChip(choice))];

    /// <summary>True while the list of presets (with the search box on top) is open.</summary>
    [ObservableProperty]
    private bool isPresetListOpen;

    /// <summary>What the buyer typed in the search box above the preset list.</summary>
    [ObservableProperty]
    private string presetSearchText = "";

    /// <summary>The quick choice pressed, so the list shows only its groups; null shows all of them.</summary>
    private PresetChip? presetChipFilter;

    [ObservableProperty]
    private bool noPresetMatches;

    public string NoPresetMatchText => $"No preset matches \"{PresetSearchText.Trim()}\".";

    partial void OnPresetSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(NoPresetMatchText));
        ApplyPresetFilter();
    }

    partial void OnIsPresetListOpenChanged(bool value)
    {
        if (value)
        {
            return;
        }

        // Closed: the next opening shows every preset again.
        presetChipFilter = null;
        PresetSearchText = "";
        ApplyPresetFilter();
    }

    private bool IsShownInPresetList(object item) =>
        item is PresetInfo preset
        && PresetSearch.Matches(preset, PresetSearchText)
        && (presetChipFilter is null || presetChipFilter.Groups.Contains(preset.Group));

    private void ApplyPresetFilter()
    {
        PresetView.Refresh();
        NoPresetMatches = PresetView.IsEmpty;
    }

    /// <summary>A quick choice opens the list with only its presets.</summary>
    [RelayCommand]
    private void ShowPresetGroup(PresetChip chip)
    {
        presetChipFilter = chip;
        PresetSearchText = "";
        ApplyPresetFilter();
        IsPresetListOpen = true;
    }

    /// <summary>The list closes first, so the question "Replace your settings?" is not asked under an open list.</summary>
    public void ChoosePreset(PresetInfo preset)
    {
        IsPresetListOpen = false;
        SelectedPreset = preset.Name;
    }

    /// <summary>Marks the quick choice that holds the chosen preset.</summary>
    private void MarkCurrentPresetChip()
    {
        string group = PresetItems.FirstOrDefault(item => item.Name == SelectedPreset)?.Group ?? "";
        foreach (PresetChip chip in PresetChips)
        {
            chip.IsCurrent = chip.Groups.Contains(group);
        }
    }
}
