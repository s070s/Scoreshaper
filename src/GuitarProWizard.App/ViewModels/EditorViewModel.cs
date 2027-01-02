using System.Collections.ObjectModel;
using System.Runtime.ExceptionServices;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;
using SkiaSharp;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The Editor area: the open song, the music as a bitmap (EditorScreen draws it), scrolling, zoom, the layout and the
/// track choice. Songs open from the files panel, by Ctrl+O, by dropping a file, or as a new song.
/// </summary>
public sealed partial class EditorViewModel : ObservableObject, IDisposable
{
    private const string NewSongTitle = "Untitled";
    private const int PlayTickMilliseconds = 40;

    /// <summary>How long after the last edit or key the song's sound is made ahead, so typing never waits for it.</summary>
    private const int PrepareAfterMilliseconds = 1000;
    private static readonly (string Label, string Name)[] LengthWords =
        [("1", "Whole"), ("1/2", "1/2"), ("1/4", "1/4"), ("1/8", "1/8"), ("1/16", "1/16"), ("1/32", "1/32")];

    private readonly Func<(string SongsFolder, string SaveFolder)> folders;
    private readonly Func<EditorSettings> editorSettings;
    private readonly Func<SheetSettings> sheetSettings;
    private readonly Action saveSettings;
    private readonly Action saveQuickly;
    private readonly Func<int> backupMinutes;
    private readonly TemplateStore templateStore = new();
    private EditorScreen? screen;
    private ClickBeat beatDot;
    private EditorMouse? mouse;
    private EditorToolbar? toolbar;
    private EditorKeyActions? keys;
    private EditorSidePanel? sidePanel;
    private EditorTransport? transport;
    private EditorMenu? menu;
    private IDisposable? menuHold;
    private IDisposable? detailsHold;
    private readonly ToolRunner toolRunner = new(new ToolSettingsStore(), Dialogs.AskTool);
    private SongOverview? songOverview;
    private (double X, double Y)? pointer;
    private WriteableBitmap? bitmap;
    private readonly SongPlayer player = new();
    private readonly SongPlayer entryPlayer = new() { LogsPlays = false };
    private bool windowIsMinimised;
    private bool pageIsShown = true;
    private bool hasSkippedTicks;
    private bool isLoopBandFocused;
    private SpeedTrainer? trainer;
    private int shownTrainerSpeed;
    private string counterText = "";
    private string scoreTempoText = "";
    private readonly DispatcherTimer playTimer = new() { Interval = TimeSpan.FromMilliseconds(PlayTickMilliseconds) };
    private readonly DispatcherTimer prepareTimer = new(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromMilliseconds(PrepareAfterMilliseconds) };
    private bool isUpdatingScroll;
    private (double Width, double Height, double Scale) viewport = (1000, 600, 1);

    /// <param name="editorSettings">The recent and pinned songs (a function, because choosing a preset replaces the settings object).</param>
    /// <param name="saveSettings">Saves the settings, so the recent list is there at the next start.</param>
    /// <param name="backupMinutes">The minutes between backup copies of unsaved changes (a function, because the setting can change while a song is open).</param>
    /// <param name="saveQuickly">The save for zoom steps and the Stamp's wheel, which come many times in a row.</param>
    /// <param name="sheetSettings">The Printed sheets settings, for the paper and the note size of Print and Export (a function, as for the preset).</param>
    public EditorViewModel(Func<(string SongsFolder, string SaveFolder)> folders, Func<EditorSettings> editorSettings, Action saveSettings,
        Func<int> backupMinutes, Action saveQuickly, Func<SheetSettings> sheetSettings)
    {
        this.saveQuickly = saveQuickly;
        EditorKeys.KeysChanged += ShowChangedKeys;
        this.folders = folders;
        this.editorSettings = editorSettings;
        this.sheetSettings = sheetSettings;
        this.saveSettings = saveSettings;
        this.backupMinutes = backupMinutes;
        backupTimer.Tick += (_, _) => OnBackupTick();
        Files = new EditorFilesViewModel(folders, editorSettings, OpenPath, saveSettings);
        SidePanel = new EditorSidePanelViewModel(RunPanel, question => Dialogs.Ask(question, "Keep the frets"), AskTuningWithCursorHeld,
            () => HearEntry(EditorAction.Fret, screen?.Cursor.Position), question => Dialogs.Ask(question, "Change the sound"), Dialogs.AskCapo,
            toolId => toolRunner.Run(EditorTools.Registry.ForId(toolId)!, screen!));
        FretboardPane = new FretboardPaneViewModel(RunPaneEdit, StepPane, HearPaneSound);
        PercussionPane = new PercussionPaneViewModel(RunPaneEdit, StepPane, AddPaneHitInRoll, HearPad);
        PianoRoll = new PianoRollViewModel(this, editorSettings, saveSettings, saveQuickly);
        PianoRoll.Show(ShowsRoll);
        StartMidiKeyboard();
        AppLook.ScoreColoursChanged += OnScoreColoursChanged;
        toolRunner.ShowsChange = editorSettings().ToolShowsChange;
        toolRunner.ShowsChangeSet = isOn =>
        {
            editorSettings().ToolShowsChange = isOn;
            saveSettings();
        };
        toolRunner.TrialChanged = Redraw;
        toolRunner.CursorMoved = () =>
        {
            // The window opens again over the music, so the name just written is drawn too.
            screen?.ShowCursor();
            Redraw();
        };
        toolRunner.BeforeTrial = FinishWhatIsWaiting;
        toolRunner.IsKeyboardInRoll = () => IsRollTheMusicPart;
        toolRunner.HoldCursor = () => transport?.HoldCursor();
        toolRunner.Confirm = (question, button, removes) => Dialogs.Ask(question, button, removesFiles: removes);
        toolRunner.ShowChordBox = state => Dialogs.AskChordBox(state, HearInWindow);
        toolRunner.ShowTempoChanges = state => Dialogs.ShowTempoChanges(state, Redraw);
        toolRunner.ShowScaleFinder = state => Dialogs.ShowScaleFinder(state, ShowScaleInPane);
        toolRunner.ShowChordLibrary = ShowChordLibrary;
        toolRunner.ShowTuner = ShowTuner;
        playTimer.Tick += (_, _) => OnPlayTick();
        waveformTimer.Tick += (_, _) => OnWaveformTick();
        prepareTimer.Tick += (_, _) =>
        {
            prepareTimer.Stop();
            transport?.PrepareAheadInBackground();
            RequestWaveformBars();
        };
        player.Finished += OnSoundFinished;
        player.TakenAway += () => EndSound(backToStart: false);
        entryPlayer.Finished += _ => entryPlayer.Stop();
        LengthChoices = EditorToolbar.Lengths.Zip(LengthWords, (length, words) => new ToolbarChoice(words.Label, words.Name, () => $"{words.Name} note length ({EditorKeys.LengthKeys()})",
            () => toolbar?.Length == length, () => Run(current => current.SetLength(length)))).ToList();
        MarkChoices =
        [
            new ToolbarChoice("•", "Dot", () => EditorKeys.WithKey("Dotted: one and a half times as long", EditorAction.Dot), () => toolbar?.HasDot == true, () => Run(current => current.ToggleDot())),
            new ToolbarChoice("••", "Double dot", () => EditorKeys.WithKey("Double dotted: one and three quarter times as long", EditorAction.DoubleDot), () => toolbar?.HasDoubleDot == true, () => Run(current => current.ToggleDoubleDot())),
            new ToolbarChoice("3", "Triplet", () => EditorKeys.WithKey("Triplet: three in the time of two", EditorAction.Triplet), () => toolbar?.IsTupletOf(3) == true, () => Run(current => current.Triplet())),
            new ToolbarChoice("⁀", "Tie", () => EditorKeys.WithKey("Tie to the note before", EditorAction.Tie), () => toolbar?.IsTied == true, () => Run(current => current.Tie())),
            new ToolbarChoice("Split", "Split note", () => EditorKeys.WithKey("Split the note into two of half the length", EditorAction.SplitNote), () => false, () => Run(current => current.Split())),
            new ToolbarChoice("Join", "Join notes", () => EditorKeys.WithKey("Join the selected notes into one", EditorAction.JoinNotes), () => false, () => Run(current => current.Join())),
            new ToolbarChoice("Rest", "Rest", () => EditorKeys.WithKey("Put a rest here", EditorAction.Rest), () => toolbar?.IsRest == true, () => RestFromToolbar()),
            new ToolbarChoice("Insert", "Insert mode", () => EditorKeys.WithKey("Insert mode: a new note pushes the music after it later. Off, it replaces what is there", EditorAction.InsertMode), () => screen?.Entry.IsInsertMode == true, ToggleInsertMode),
        ];
        VoiceChoices = Enumerable.Range(1, AddVoiceCommand.MostVoices).Select(voice => new ToolbarChoice($"{voice}", $"Voice {voice}",
            () => $"Type in voice {voice} ({EditorKeys.VoiceShortcut(voice)})",
            () => IsActiveVoice(voice), () => PickStatus(StatusPickKind.Voice, voice - 1))).ToList();
    }

    /// <summary>The length buttons, whole to 32nd.</summary>
    public IReadOnlyList<ToolbarChoice> LengthChoices { get; }

    /// <summary>The dot, triplet, tie and rest buttons.</summary>
    public IReadOnlyList<ToolbarChoice> MarkChoices { get; }

    /// <summary>The voice buttons 1 to 4: the one that is on is the voice typing goes to; a click makes another voice the one (the Voice menu's lines do the same).</summary>
    public IReadOnlyList<ToolbarChoice> VoiceChoices { get; }

    /// <summary>The files panel on the left.</summary>
    public EditorFilesViewModel Files { get; }

    /// <summary>The side panel on the right: this note, the track and the bar.</summary>
    public EditorSidePanelViewModel SidePanel { get; }

    /// <summary>The files panel and the side panel can each be hidden to give the music more room.</summary>
    [ObservableProperty]
    private bool isFilesPanelShown = true;

    /// <summary>Full screen (View menu, Alt+Enter): the main window covers the whole screen without its frame (MainWindow follows this switch). Not saved: every start is a normal window.</summary>
    [ObservableProperty]
    private bool isFullScreen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsSidePanel))]
    private bool isSidePanelShown = true;

    /// <summary>The side panel is on screen: it is not hidden and a song is open.</summary>
    public bool ShowsSidePanel => HasSong && IsSidePanelShown;

    public void Dispose()
    {
        AppLook.ScoreColoursChanged -= OnScoreColoursChanged;
        EditorKeys.KeysChanged -= ShowChangedKeys;
        StopMidiKeyboard();
        PianoRoll.Dispose();
        ForgetBackups();
        playTimer.Stop();
        prepareTimer.Stop();
        waveformTimer.Stop();
        backingLoad?.Cancel();
        backingPlayer.Dispose();
        player.Dispose();
        entryPlayer.Dispose();
        transport?.Dispose();
        screen?.Dispose();
    }

    public ObservableCollection<TrackChoice> TrackChoices { get; } = [];

    /// <summary>The slider thumb the mouse holds in the track strip: the track, whether it is the volume (else the pan), and the levels from before the drag.</summary>
    private (int Track, bool IsVolume, TrackLevels Before)? levelDrag;

    /// <summary>True while the mouse drags the thumb of a volume or pan slider.</summary>
    public bool IsDraggingLevel => levelDrag is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSong))]
    [NotifyPropertyChangedFor(nameof(HasNoSong))]
    private string songTitle = "";

    /// <summary>The plain sentence when a song could not be opened.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    [NotifyPropertyChangedFor(nameof(ShownMessage))]
    private string message = "";

    /// <summary>How the message looks: an Error for a refusal or a problem (what a new message is), an Info for a confirmation (see <see cref="ShowNotice"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShownMessageKind))]
    private NoticeKind messageKind = NoticeKind.Error;

    // While the mouse button is down the line keeps what it showed at the press.
    private readonly HeldMessage heldMessage = new();
    private NoticeKind heldMessageKind;

    public NoticeKind ShownMessageKind => heldMessage.IsHeld ? heldMessageKind : MessageKind;

    public bool HasMessage => heldMessage.Shown(Message).Length > 0;

    /// <summary>Goes up when a refusal comes again, so the line is spoken once more (<see cref="RepeatedNotice"/>).</summary>
    [ObservableProperty]
    private int messageRepeats;

    /// <summary>The message as the notice shows it: a dot inside a track name does not end its bold first sentence.</summary>
    public string ShownMessage => NoticeNames.WithTrackNames(heldMessage.Shown(Message), screen?.Score.Tracks.Select(track => track.Name) ?? []);

    /// <summary>The left mouse button went down somewhere in the Editor.</summary>
    public void HoldMessageLine()
    {
        heldMessageKind = MessageKind;
        heldMessage.Press(Message);
    }

    /// <summary>The button is up again, or the mouse was taken away: the line shows what was written meanwhile.</summary>
    public void LetMessageLineGo()
    {
        if (!heldMessage.IsHeld)
        {
            return;
        }

        heldMessage.Release();
        OnPropertyChanged(nameof(ShownMessage));
        OnPropertyChanged(nameof(HasMessage));
        OnPropertyChanged(nameof(ShownMessageKind));
    }

    // A new message is a refusal or a problem unless its writer says otherwise.
    partial void OnMessageChanged(string value)
    {
        heldMessage.Written(value);
        MessageKind = NoticeKind.Error;
        // While a take runs an emptied line says so again: it is the one clear sign of the take.
        if (value.Length == 0 && scoreTake.IsRecording)
        {
            ShowNotice(RecordingStatus);
        }
    }

    /// <summary>Shows a sentence that says something worked or is only good to know, so it does not look like a failure.</summary>
    public void ShowNotice(string message)
    {
        heldMessage.Written(message);
        Message = message;
        MessageKind = NoticeKind.Info;
    }

    /// <summary>Shows what an edit said: a refusal as an Error, the sentence of a finished edit as an Info.</summary>
    private void ShowResult(EditResult result)
    {
        var line = EditMessage.Of(result);
        ShowResult(line.Text, success: !line.IsError);
    }

    /// <summary>Playing again after an edit clears the message line, so the edit's warning is shown once more.</summary>
    private void ShowWarningAgain(EditResult result)
    {
        if (result.Success && result.Message.Length > 0)
        {
            ShowResult(result);
        }
    }

    private void ShowResult(string text, bool success)
    {
        MessageRepeats = RepeatedNotice.CountAfter(MessageRepeats, Message, text, isRefusal: !success);
        heldMessage.Written(text);
        Message = text;
        MessageKind = success ? NoticeKind.Info : NoticeKind.Error;
    }

    /// <summary>The end of the status line while the pointer is over an empty string: what a click does there.</summary>
    [ObservableProperty]
    private string hoverHint = "";

    private string shownDrawProblem = "";

    [ObservableProperty]
    private ImageSource? picture;

    /// <summary>The whole-song strip above the music (EditorOverview): its model, and a counter that says it must be drawn again.</summary>
    [ObservableProperty]
    private SongOverview? overview;

    [ObservableProperty]
    private int overviewVersion;

    /// <summary>The Go to box (Ctrl+G or its button): open or not, what is typed, and the sentence when the number does not fit.</summary>
    [ObservableProperty]
    private bool isGoToOpen;

    [ObservableProperty]
    private string goToText = "";

    [ObservableProperty]
    private string goToMessage = "";

    /// <summary>True while a song is read on a pool thread; the Editor shows OpeningText over the old song, which cannot be edited meanwhile.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand), nameof(SaveAsCommand), nameof(SaveCopyCommand))]
    private bool isOpening;

    [ObservableProperty]
    private string openingText = "";

    /// <summary>Tells which song opening is the newest, so the result of an older one is dropped.</summary>
    private readonly LatestOpen openings = new(step => Application.Current?.Dispatcher.BeginInvoke(step));

    /// <summary>The cursor, selection and red bar marks drawn over the picture (ScoreOverlay).</summary>
    [ObservableProperty]
    private IReadOnlyList<OverlayShape> overlayShapes = [];

    [ObservableProperty]
    private string tracksText = "";

    /// <summary>Where the open song lives: "Your songs", "Made by ScoreShaper", "Other folder" or "New song".</summary>
    [ObservableProperty]
    private string fileLocation = "";

    /// <summary>The path of the open song, "" for a new one; the window's title and the tip of the place beside the song's title come from it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FileTip))]
    private string shownFilePath = "";

    public string FileTip => EditorSaving.FileTip(ShownFilePath);

    /// <summary>The blue dot of the file name: the song has changes that are not saved.</summary>
    [ObservableProperty]
    private bool hasUnsavedChanges;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UndoCommand))]
    private bool canUndo;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RedoCommand))]
    private bool canRedo;

    // The tips are made when the Editor page first asks for them, so the start does not build the key table (EditorKeys) for a page nobody has opened.
    private string? undoTip;
    private string? redoTip;

    public string UndoTip
    {
        get => undoTip ??= EditorKeys.WithKey("Nothing to undo", EditorAction.Undo);
        private set => SetProperty(ref undoTip, value);
    }

    public string RedoTip
    {
        get => redoTip ??= EditorKeys.WithKey("Nothing to redo", EditorAction.Redo);
        private set => SetProperty(ref redoTip, value);
    }

    /// <summary>The words of the status line under the music.</summary>
    [ObservableProperty]
    private StatusLine status = new("", "", "", "", "", "", "");

    [ObservableProperty]
    private string zoomText = "100%";

    [ObservableProperty]
    private int scrollMaximum;

    /// <summary>How many bars are in view: the scroll bar's thumb size and its page step.</summary>
    [ObservableProperty]
    private int barsInView = 1;

    [ObservableProperty]
    private int scrollValue;

    /// <summary>The page view's sideways scroll bar (pixels): shown only when a bar is wider than the music area at this zoom.</summary>
    [ObservableProperty]
    private double sideScrollMaximum;

    [ObservableProperty]
    private double sideScrollValue;

    [ObservableProperty]
    private double sideScrollPage = 1;

    [ObservableProperty]
    private bool showsSideScroll;

    /// <summary>The line view's upright scroll bar (pixels): shown only when its one line is higher than the music area.</summary>
    [ObservableProperty]
    private double topScrollMaximum;

    [ObservableProperty]
    private double topScrollValue;

    [ObservableProperty]
    private double topScrollPage = 1;

    [ObservableProperty]
    private bool showsTopScroll;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLineLayout))]
    private bool isPageLayout = true;

    [ObservableProperty]
    private bool hideEmptyStaves;

    public bool HasSong => screen is not null;

    public bool HasNoSong => screen is null;

    public bool IsLineLayout => !IsPageLayout;

    /// <summary>Where typing goes: 0 = the tab, 1 = the staff (the Tab / Staff switch; a click on a staff note changes it).</summary>
    public int TypingIndex
    {
        get => screen?.Cursor.Kind == StaffKind.Standard ? 1 : 0;
        set
        {
            if (screen is not null && value is 0 or 1 && value != TypingIndex)
            {
                var result = screen.Cursor.SwitchStaff();
                if (!result.Success)
                {
                    ShowMessage(result.Message);
                    // The switch goes back to the staff that typing still goes to.
                    OnPropertyChanged(nameof(TypingIndex));
                    return;
                }

                UpdateOverlay();
            }
        }
    }

    /// <summary>How a click, a drag and a Select tool join the old selection: 0 = New, 1 = Add, 2 = Subtract (the Select switch; its key steps through them).</summary>
    public int SelectModeIndex
    {
        get => (int)(screen?.Selection.Mode ?? SelectionMode.New);
        set
        {
            if (screen is not null && Enum.IsDefined((SelectionMode)value))
            {
                screen.Selection.Mode = (SelectionMode)value;
            }
        }
    }

    /// <summary>Tells the model how big the music area is (in device pixels) and draws the music for that size.</summary>
    public void SetViewport(double widthPixels, double heightPixels, double pixelScale)
    {
        if (widthPixels < 1 || heightPixels < 1)
        {
            return;
        }

        viewport = (widthPixels, heightPixels, pixelScale);
        screen?.SetViewport((int)widthPixels, (int)heightPixels, pixelScale);
        Redraw();
    }

    /// <summary>Scrolls by lines (page layout) or by four bars (one line); the cursor does not move.</summary>
    public void ScrollLines(int lines)
    {
        if (screen is null)
        {
            return;
        }

        screen.ScrollLines(lines);
        PauseFollowing();
        Redraw();
    }

    public void ChangeZoom(int steps)
    {
        if (screen is null)
        {
            return;
        }

        double zoomBefore = screen.Zoom;
        bool fittedBefore = screen.FitsWidth;
        screen.StepZoom(steps);
        // At the end of the zoom a step changes nothing, so there is nothing to save or draw.
        if (screen.Zoom == zoomBefore && screen.FitsWidth == fittedBefore)
        {
            return;
        }

        RememberView();
        Redraw();
    }

    /// <summary>Fit width (View menu, the Fit button): the sheet fills the music area's width and follows the window's size. + and - end it.</summary>
    public bool FitsWidth
    {
        get => screen?.FitsWidth ?? editorSettings().FitsWidth;
        set
        {
            if (screen is null || value == screen.FitsWidth)
            {
                return;
            }

            screen.SetFitsWidth(value);
            RememberView();
            Redraw();
        }
    }

    /// <summary>Colour voices (View menu): voices 2 to 4 are drawn in their own colours in the score and the piano roll; saved, never in the song or the print.</summary>
    public bool ColourVoices
    {
        get => editorSettings().ColourVoices;
        set
        {
            var settings = editorSettings();
            if (value == settings.ColourVoices)
            {
                return;
            }

            settings.ColourVoices = value;
            saveSettings();
            screen?.SetColourVoices(value);
            OnPropertyChanged();
            Redraw();
            PianoRoll.ShowColourChange();
        }
    }

    /// <summary>Edit one voice (View menu): the active voice is drawn in full and is the only one a click picks, the others are faded; saved, never in the song or the print.</summary>
    public bool EditOneVoice
    {
        get => editorSettings().EditOneVoice;
        set
        {
            var settings = editorSettings();
            if (value == settings.EditOneVoice)
            {
                return;
            }

            settings.EditOneVoice = value;
            saveSettings();
            screen?.SetEditOneVoice(value);
            OnPropertyChanged();
            Redraw();
        }
    }

    /// <summary>Hide empty rests (View menu): the whole-bar rests of voices 2 to 4 are not drawn, and stay in the song; apart from the sheets' Hide extra voice; saved.</summary>
    public bool HideEmptyRests
    {
        get => editorSettings().HideEmptyRests;
        set
        {
            var settings = editorSettings();
            if (value == settings.HideEmptyRests)
            {
                return;
            }

            settings.HideEmptyRests = value;
            saveSettings();
            screen?.SetHideEmptyRests(value);
            OnPropertyChanged();
            Redraw();
        }
    }

    /// <summary>Multi-bar rests (View menu): two or more empty bars are drawn as one number over a thick bar, and open while the cursor is in them; the song is never changed; saved.</summary>
    public bool MultiBarRests
    {
        get => editorSettings().MultiBarRests;
        set
        {
            var settings = editorSettings();
            if (value == settings.MultiBarRests)
            {
                return;
            }

            settings.MultiBarRests = value;
            saveSettings();
            screen?.SetMultiBarRests(value);
            OnPropertyChanged();
            Redraw();
        }
    }

    /// <summary>Concert pitch (View menu): every staff is drawn, on screen and in the printed sheets, at the sounding pitch; the song is never changed; saved.</summary>
    public bool ConcertPitch
    {
        get => editorSettings().ConcertPitch;
        set
        {
            var settings = editorSettings();
            if (value == settings.ConcertPitch)
            {
                return;
            }

            settings.ConcertPitch = value;
            saveSettings();
            screen?.SetConcertPitch(value);
            OnPropertyChanged();
            Redraw();
        }
    }

    /// <summary>The zoom, Fit width and layout are saved, so the next song opens the same way.</summary>
    private void RememberView()
    {
        if (screen is null)
        {
            return;
        }

        var settings = editorSettings();
        settings.ZoomPercent = (int)Math.Round(screen.Zoom * 100);
        settings.FitsWidth = screen.FitsWidth;
        settings.UsesLineLayout = screen.Layout == EditorLayout.HorizontalLine;
        saveQuickly();
        OnPropertyChanged(nameof(FitsWidth));
    }

    /// <summary>Reset all settings: the tool windows open with their first values again.</summary>
    public void ForgetToolValues() => toolRunner.Settings.Clear();

    /// <summary>
    /// All settings were put back: everything here that is shown from them is read again. The open song is drawn with the new view choices and plays with
    /// the new play choices, the piano roll shows or hides, and the tool windows take the new "show the change in the music" switch.
    /// </summary>
    public void SettingsReplaced()
    {
        toolRunner.ShowsChange = editorSettings().ToolShowsChange;
        PianoRoll.Show(ShowsRoll);
        if (screen is not null)
        {
            screen.IsScoreHidden = !ShowsScore;
            ShowSavedView();
            ApplyPlaySettings();
            ShowScoreAgain();
            PianoRoll.ShowColourChange();
            PublishScoreVoice();
            Redraw();
        }

        // Every property reads the settings again.
        OnPropertyChanged(string.Empty);
    }

    /// <summary>A song opens at the saved zoom (or Fit width), layout and Hide empty staves.</summary>
    private void ShowSavedView()
    {
        var settings = editorSettings();
        bool usesPage = !settings.UsesLineLayout;
        screen!.SetLayout(usesPage ? EditorLayout.Page : EditorLayout.HorizontalLine);
        screen.SetZoom(settings.ZoomPercent / 100.0);
        screen.SetFitsWidth(settings.FitsWidth);
        screen.SetHideEmptyStaves(settings.HideEmptyStaves);
        screen.SetColourVoices(settings.ColourVoices);
        screen.SetEditOneVoice(settings.EditOneVoice);
        screen.SetHideEmptyRests(settings.HideEmptyRests);
        screen.SetMultiBarRests(settings.MultiBarRests);
        screen.SetConcertPitch(settings.ConcertPitch);
        HideEmptyStaves = settings.HideEmptyStaves;
        IsPageLayout = usesPage;
        OnPropertyChanged(nameof(FitsWidth));
    }

    /// <summary>
    /// A press on the music: a tempo, signature, capo or repeat mark opens its field in the side panel, the tuning mark the tuning window and a line of the title frame the
    /// Song information window at that line's box; otherwise the
    /// clicked track's staff makes that track the active one, and the cursor and selection follow what was hit (EditorMouse).
    /// </summary>
    public void ClickAt(double x, double y, bool add, bool box, bool extend = false, bool isRepeat = false)
    {
        // A click is the answer to the line it found: that one goes away; a line written during this press (a box that handed over its text) stays.
        if (heldMessage.ClickTakesLineAway)
        {
            Message = "";
        }

        if (FocusLoopBandAt(x, y))
        {
            return;
        }

        int? track = screen?.TrackAt(x, y);
        pointer = null;
        var mark = screen?.FieldAt(x, y);
        if (mark is not null && TitleFrame.KeyOf(mark.Kind) is { } songInformationBox)
        {
            OpenSongInformation(songInformationBox);
            return;
        }

        // The Tempo box shows only the tempo at the start of a bar; a mark inside one is changed in the Tempo changes window.
        if (mark is { Kind: FieldKind.Tempo, RatioPosition: > 0 })
        {
            OpenTempoChanges(mark);
            return;
        }

        if (mark is not null && sidePanel is not null)
        {
            // Held before the cursor goes to the mark's bar; a tuning window holds it on its own.
            if (!EditorSidePanel.IsChangedInWindow(EditorSidePanel.FieldOf(mark.Kind)))
            {
                HoldForDetails();
            }

            var field = sidePanel.Open(mark, track);
            IsSidePanelShown = true;
            UpdateOverlay();
            if (EditorSidePanel.IsChangedInWindow(field))
            {
                SidePanel.ChangeTuningCommand.Execute(null);
                return;
            }

            SidePanel.Focus(field);
            return;
        }

        mouse?.Press(x, y, add, box, extend, isRepeat);
        UpdateOverlay();
        PlayFromNewPlace();
    }

    /// <summary>A click on a tempo mark inside a bar: the Tempo changes window opens on that mark's row.</summary>
    private void OpenTempoChanges(FieldHit mark)
    {
        screen!.TempoMarkToShow = (mark.Bar, mark.RatioPosition);
        RunMenu(new MenuEntry("Tempo changes", Run: () => toolRunner.Run(EditorTools.Registry.ForId(TempoChangesWindowState.ToolId)!, screen!)));
    }

    /// <summary>A click on a line of the title frame: the Song information window opens with that line's box active.</summary>
    private void OpenSongInformation(string boxKey)
    {
        toolRunner.FocusNextRunOn(boxKey);
        RunMenuLine(EditorAction.SongInformation);
        toolRunner.FocusNextRunOn(); // a line that did not reach the runner must not leave the focus for a later run
    }

    /// <summary>The pointer moved over the music with no button down: the empty spot under it shows a faint note.</summary>
    public void HoverAt(double x, double y)
    {
        pointer = (x, y);
        RebuildOverlay();
    }

    public void HoverEnd()
    {
        pointer = null;
        RebuildOverlay();
    }

    /// <summary>The pointer moved with the button down.</summary>
    public void DragTo(double x, double y)
    {
        mouse?.Drag(x, y);
        UpdateOverlay();
    }

    /// <summary>Esc during a drag on the score: false when none is under way.</summary>
    public bool CancelClick()
    {
        if (mouse?.Cancel() != true)
        {
            return false;
        }

        UpdateOverlay();
        return true;
    }

    public void ReleaseClick()
    {
        mouse?.Release();
        UpdateOverlay();
    }

    /// <summary>A press on the overview strip (<paramref name="width"/> is its width): the cursor goes to that bar and track, and the window scrolls to it.</summary>
    public void OverviewPress(double x, double y, double width)
    {
        if (screen is null || songOverview is null || !songOverview.Press(x, y, width))
        {
            return;
        }

        ShowOverviewCursor();
    }

    /// <summary>A double-click on the overview strip: the cursor goes to that bar and the Section window opens for it.</summary>
    public void OverviewDoubleClick(double x, double y, double width)
    {
        if (screen is null || songOverview?.DoubleClick(x, y, width) is not { } action)
        {
            return;
        }

        ShowOverviewCursor();
        RunAction(action);
    }

    /// <summary>A key on the overview strip (arrows, Home and End): the cursor moves as after a click on that bar and track.</summary>
    public void OverviewKey(OverviewMove move)
    {
        if (screen is null || songOverview is null || !songOverview.Move(move))
        {
            return;
        }

        // A refusal speaks of the place the cursor leaves.
        Message = "";
        ShowOverviewCursor();
    }

    private void ShowOverviewCursor()
    {
        pointer = null;
        ShowCursorMove();
        ScrollRollToCursor();
        PlayFromNewPlace();
    }

    /// <summary>The overview strip with the button down: the bars from the press to here are selected.</summary>
    public void OverviewDrag(double x, double y, double width)
    {
        songOverview?.Drag(x, y, width);
        UpdateOverlay();
    }

    /// <summary>Esc during a drag on the overview strip: false when none is under way.</summary>
    public bool CancelOverviewDrag()
    {
        if (songOverview?.Cancel() != true)
        {
            return false;
        }

        UpdateOverlay();
        return true;
    }

    public void OverviewRelease()
    {
        songOverview?.Release();
        // A refusal goes away once the button is up: before that the strip and the music would slide under the pressed mouse.
        if (heldMessage.ClickTakesLineAway)
        {
            Message = "";
        }
    }

    /// <summary>The tooltip of the strip cell under the pointer.</summary>
    public string OverviewTipAt(double x, double y, double width) => songOverview?.TipAt(x, y, width) ?? "";

    /// <summary>A right-click on a track row of the strip: that track becomes the active one and its menu opens (the same lines as a right-click left of a bar).</summary>
    public IReadOnlyList<MenuEntry> OverviewMenuAt(double x, double y, double width)
    {
        if (songOverview?.ClickCellAt(x, y, width) is not { } cell)
        {
            return [];
        }

        return TrackMenu(cell.Track);
    }

    /// <summary>The menu key on the strip: the menu of the cursor's track, and where its row is (units of the strip).</summary>
    public (IReadOnlyList<MenuEntry> Items, double Top) OverviewMenuAtCursor()
    {
        if (screen is null || songOverview is null)
        {
            return ([], 0);
        }

        int track = screen.Cursor.Track;
        return (TrackMenu(track), songOverview.RowTop(track));
    }

    private IReadOnlyList<MenuEntry> TrackMenu(int track)
    {
        if (menu is null)
        {
            return [];
        }

        pointer = null;
        int shownTracksBefore = screen!.ShownTracks.Count;
        menu.Select(null, track);
        if (screen.ShownTracks.Count != shownTracksBefore)
        {
            Redraw();
        }
        else
        {
            UpdateOverlay();
        }

        return menu.Items(MenuTarget.Track);
    }

    // The red line spoke of the number before.
    partial void OnGoToTextChanged(string value) => GoToMessage = "";

    /// <summary>The Go to button or Ctrl+G: opens the box with an empty entry.</summary>
    public void OpenGoTo()
    {
        GoToText = "";
        GoToMessage = "";
        IsGoToOpen = true;
    }

    /// <summary>The Go to box's button or Enter: moves the cursor to the bar typed and scrolls to it; a number that does not fit gets a plain sentence.</summary>
    [RelayCommand]
    private void GoToBar()
    {
        if (screen is null)
        {
            return;
        }

        var result = EditorGoTo.Run(screen, GoToText);
        GoToMessage = result.Success ? "" : result.Message;
        if (!result.Success)
        {
            return;
        }

        IsGoToOpen = false;
        Message = "";
        ShowCursorMove();
        ScrollRollToCursor();
        PlayFromNewPlace();
    }

    /// <summary>The song strip and Go to bar scroll the roll to the cursor's bar too, in the roll alone and under the score (FR-T13, FR-T14).</summary>
    private void ScrollRollToCursor()
    {
        if (screen is null || !ShowsRoll)
        {
            return;
        }

        syncedFirstBar = screen.FirstBar;
        PianoRoll.ScrollToBar(screen.Cursor.Bar);
    }

    /// <summary>After the cursor moved on its own (not by a key): the score and the roll scroll to it when it is out of view.</summary>
    private void ShowCursorMove()
    {
        ShowCursorMoveInScore();
        RevealCursorInRoll();
    }

    /// <summary>The same for the score alone, for a move that was made in the roll.</summary>
    private void ShowCursorMoveInScore()
    {
        if (screen!.ShowCursor())
        {
            Redraw();
            return;
        }

        UpdateOverlay();
    }

    /// <summary>The roll goes to the cursor when it is outside; while the play line scrolls the roll, the play line says where it is.</summary>
    private void RevealCursorInRoll(bool includePitches = false)
    {
        if (screen is null || !ShowsRoll || transport?.FollowsNow(isHolding: false) == true)
        {
            return;
        }

        PianoRoll.RevealCursorInView(includePitches);
    }

    /// <summary>The Go to box's label: always "Bar number or section".</summary>
    public string GoToPrompt => EditorGoTo.Prompt;

    /// <summary>
    /// The song's sound is made ahead only after a quiet second (no edit and no key): its first step reads the live song and holds the window for about 80 ms,
    /// which must not fall between two keys of a person who is typing.
    /// </summary>
    private void RestartPrepareWait()
    {
        if (!prepareTimer.IsEnabled)
        {
            return;
        }

        prepareTimer.Stop();
        prepareTimer.Start();
    }

    /// <summary>True when a letter A to G typed in the score writes a note: the cursor's track cannot have tab (a piano).</summary>
    public bool TrackTakesLetters => screen?.LettersWriteNotes == true;

    /// <summary>A key pressed in the music (EditorKeys is the list): runs it and shows the result. False when the key is not one of the Editor's, so Windows handles it.</summary>
    public bool PressKey(string keyName, bool ctrl, bool shift) => PressKey(keyName, ctrl, shift, false);

    /// <summary>As the other PressKey, with Alt held (Ctrl+Alt+Left and Ctrl+Alt+Right go to the previous and next section).</summary>
    public bool PressKey(string keyName, bool ctrl, bool shift, bool alt) =>
        RunKeyRow(EditorKeys.FindInScore(keyName, ctrl, shift, alt, TrackTakesLetters), keyName);

    /// <summary>Runs a row of the key list (null: the key is not one of the Editor's). A menu line comes here with its own row, so no key is looked up.</summary>
    private bool RunKeyRow(EditorKey? key, string keyName)
    {
        EditTiming.Begin($"key:{keyName}");
        RestartPrepareWait();
        if (key is null || key.Action is EditorAction.OpenSong or EditorAction.Save || screen is null || keys is null)
        {
            return false;
        }

        // The loop band stays chosen until the next action only, so a later Esc clears the selection as usual.
        if (isLoopBandFocused && !EditorKeys.KeepsLoopBandFocus(key.Action))
        {
            isLoopBandFocused = false;
            RebuildOverlay();
        }

        if (key.Action == EditorAction.GoToBar)
        {
            OpenGoTo();
            return true;
        }

        if (key.Action == EditorAction.RenameSong)
        {
            RenameOpenSong();
            return true;
        }

        if (key.Action is EditorAction.PlayPause or EditorAction.StopPlay)
        {
            RunPlayKey(key.Action);
            return true;
        }

        if (key.Action == EditorAction.NextToCheck)
        {
            NextToCheck();
            return true;
        }

        if (key.Action == EditorAction.ClearSelection && isLoopBandFocused)
        {
            // Esc with the loop band clicked takes the loop away (the selection stays as it is).
            screen.ClearTheLoop();
            return true;
        }

        if (key.Action == EditorAction.ClearSelection)
        {
            pointer = null; // the faint note and its hint go until the pointer moves again
        }

        if (key.Action == EditorAction.Rest)
        {
            EnterHeldMidiChord();
        }

        var before = screen.Cursor.Position;
        bool wasPlaying = transport?.IsPlaying == true;
        int shownTracksBefore = screen.ShownTracks.Count;
        var result = keys.Do(key, keyName);
        ShowResult(result);
        bool isTrackShownAgain = screen.ShownTracks.Count != shownTracksBefore;
        if (isTrackShownAgain)
        {
            // Undo and redo can change the number of tracks, so the list is made again before its states are shown.
            RefreshTrackChoices();
            UpdateSilentTracks();
        }

        bool isPaging = key.Action is EditorAction.PageUp or EditorAction.PageDown;
        if (result.Success && isPaging)
        {
            PauseFollowing();
        }

        if (result.Success)
        {
            HearEntry(key.Action, before);
            if (EditorTransport.RestartsPlay(key.Action, IsTakeRunning))
            {
                PlayFromNewPlace();
            }

            if (key.Action is EditorAction.Undo or EditorAction.Redo)
            {
                PlayAgainIfWasPlaying(wasPlaying);
            }

            ShowWarningAgain(result);
            ShowPartNotes(result);
        }

        // Asked first, so a track shown again does not keep the cursor out of view; the page keys scroll away from it on purpose.
        bool isScrolled = result.Success && !isPaging && screen.ShowCursor();
        if (result.Success && (isScrolled || isPaging || isTrackShownAgain || key.Action is EditorAction.Undo or EditorAction.Redo))
        {
            Redraw();
            if (key.Action is EditorAction.Undo or EditorAction.Redo)
            {
                RevealCursorInRoll(includePitches: true);
            }

            return true;
        }

        if (result.Success)
        {
            Finished(result);
            return true;
        }

        UpdateOverlay();
        return true;
    }

    /// <summary>A right-click on the music: the cursor goes to what was hit and the lines of its menu come back (none when the click was off the staves).</summary>
    public IReadOnlyList<MenuEntry> MenuAt(double x, double y)
    {
        if (screen is null || menu is null)
        {
            return [];
        }

        int? track = screen.TrackAt(x, y);
        pointer = null;
        HoldForMenu(); // before the cursor goes to what was hit
        var target = menu.Select(screen.HitAt(x, y), track);
        UpdateOverlay();
        return target is null ? [] : menu.Items(target.Value);
    }

    /// <summary>The menu key or Shift+F10: the lines of the selected item's menu, and the point (bitmap pixels) under the cursor where the menu opens.</summary>
    public (IReadOnlyList<MenuEntry> Items, double X, double Y) MenuAtCursor()
    {
        if (screen is null || menu is null)
        {
            return ([], 0, 0);
        }

        HoldForMenu(); // before the lines are made
        var spot = OverlayShapes.FirstOrDefault(shape => shape.Kind == OverlayKind.CursorNote) ?? OverlayShapes.FirstOrDefault(shape => shape.Kind == OverlayKind.CursorColumn);
        return (menu.Items(menu.TargetAtCursor()), spot?.X ?? 0, spot is null ? 0 : spot.Y + spot.Height);
    }

    /// <summary>A line of a context menu was chosen: a field line opens the side panel field (the tuning line the tuning window), an edit line runs and shows its result.</summary>
    public void RunMenu(MenuEntry entry)
    {
        TakeTypedValue();
        if (screen is null)
        {
            return;
        }

        if (entry.Opens is { } field)
        {
            if (!EditorSidePanel.IsChangedInWindow(field))
            {
                HoldForDetails();
            }

            IsSidePanelShown = true;
            UpdateOverlay();
            if (EditorSidePanel.IsChangedInWindow(field))
            {
                SidePanel.ChangeTuningCommand.Execute(null);
                return;
            }

            SidePanel.Focus(field);
            return;
        }

        var result = RunWithCursorHeld(entry.Run);
        ShowResult(result); // a finished edit says something only when a tool skipped part of its work (the beats it could not play)
        ShowPartNotes(result);
        if (result.Success && result.Message.Length == 0)
        {
            // A line of the menu that started the play, or muted a track, cleared the message line just now.
            ShowNothingHeard();
        }
        if (!result.Success)
        {
            UpdateOverlay();
            return;
        }

        if (result.ChangedBars.Count == 0)
        {
            // A change that names no bar (a track's view, order or removal, a selection) can show anywhere: all lines are drawn again.
            screen.SetTracks(screen.ShownTracks.ToList());
            Redraw();
            return;
        }

        Finished(result);
        if (entry.Action == EditorAction.GuitarBend)
        {
            HearBend(screen.Selection.ItemsInMusicOrder.FirstOrDefault(item => !item.IsWholeBeat)?.Position);
        }
    }

    /// <summary>Runs a menu line; a window it asks with (bar count, sound, kit map, a yes or no question) works on the place the menu meant.</summary>
    private EditResult RunWithCursorHeld(Func<EditResult>? run)
    {
        using var hold = transport?.HoldCursor();
        return run?.Invoke() ?? EditResult.Done([]);
    }

    private bool AskTuningWithCursorHeld(TuningWindowState state)
    {
        using var hold = transport?.HoldCursor();
        return Dialogs.AskTuning(state, HearInWindow);
    }

    /// <summary>The playing song leaves the cursor alone from now until the menu that opens next is closed.</summary>
    public void HoldForMenu()
    {
        menuHold?.Dispose();
        menuHold = transport?.HoldCursor();
    }

    /// <summary>The menu that is about to open takes over the hold and gives it back when it is closed; null when none was taken.</summary>
    public IDisposable? TakeMenuHold()
    {
        var hold = menuHold;
        menuHold = null;
        return hold;
    }

    /// <summary>The playing song leaves the cursor alone while a box of Details is in use (<see cref="ReleaseDetailsHold"/>).</summary>
    public void HoldForDetails()
    {
        detailsHold?.Dispose(); // one of an earlier song does nothing any more
        detailsHold = transport?.HoldCursor();
    }

    /// <summary>The box of Details lost the keyboard, or never got it.</summary>
    public void ReleaseDetailsHold()
    {
        detailsHold?.Dispose();
        detailsHold = null;
    }

    /// <summary>The tooltip of the red bar mark under the pointer, else the drum and its MIDI number on a drum staff, or "".</summary>
    public string TipAt(double x, double y)
    {
        string barTip = EditorOverlay.TipAt(OverlayShapes, x, y);
        return barTip.Length > 0 ? barTip : screen?.DrumTipAt(x, y) ?? "";
    }

    /// <summary>Applies an edit and shows the changed lines at once; the rest of the window is drawn again when the window is idle.</summary>
    public EditResult Apply(IEditCommand command)
    {
        if (screen is null)
        {
            return EditResult.Refused("Open a song first.");
        }

        return Finished(screen.Apply(command));
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        bool wasPlaying = transport?.IsPlaying == true;
        Run(_ => screen!.Undo(), redrawsAll: true);
        PlayAgainIfWasPlaying(wasPlaying);
    }

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
        bool wasPlaying = transport?.IsPlaying == true;
        Run(_ => screen!.Redo(), redrawsAll: true);
        PlayAgainIfWasPlaying(wasPlaying);
    }

    /// <summary>Closes the song; changes that are not saved are asked about first.</summary>
    [RelayCommand]
    private void CloseSong()
    {
        if (screen is null || !ConfirmLeave())
        {
            return;
        }

        CloseWithoutAsking();
    }

    /// <summary>Closes the song; the caller has asked about its unsaved changes already.</summary>
    private void CloseWithoutAsking()
    {
        if (screen is null)
        {
            return;
        }

        ForgetHeldScoreKeys();
        ForgetBackups();
        StopSound();
        ForgetBackingAudio();
        transport?.Dispose();
        transport = null;
        keptLaneValues = screen.LaneClipboard;
        screen.Dispose();
        screen = null;
        PianoRoll.SetSong(null);
        PublishScoreVoice();
        mouse = null;
        toolbar = null;
        keptClipboard = EditorClipboard;
        keys = null;
        sidePanel = null;
        menu = null;
        songOverview = null;
        Overview = null;
        IsGoToOpen = false;
        bitmap = null;
        Picture = null;
        OverlayShapes = [];
        HoverHint = "";
        TrackChoices.Clear();
        SongTitle = "";
        // The toolbar is not refreshed without a song, so its dot and Undo and Redo are reset here.
        HasUnsavedChanges = false;
        CanUndo = false;
        CanRedo = false;
        UndoTip = EditorKeys.WithKey("Nothing to undo", EditorAction.Undo);
        RedoTip = EditorKeys.WithKey("Nothing to redo", EditorAction.Redo);
        TracksText = "";
        Message = "";
        SaveNoticeText = "";
        openSong = null;
        OnPropertyChanged(nameof(HasSong));
        OnPropertyChanged(nameof(HasNoSong));
        OnPropertyChanged(nameof(ShowsSidePanel));
        RefreshReview();
        RefreshSaveState();
        if (PerfLog.IsOn)
        {
            // After the window has let go of the song (idle priority), so the mark says what a closed song still keeps alive.
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => PerfLog.LiveMemoryMark("Editor closed, after a full collection"));
        }
    }

    /// <summary>A change made in the side panel: runs it, shows it, and says in plain words when it was refused.</summary>
    private void RunPanel(Func<EditorSidePanel, EditResult> action)
    {
        if (sidePanel is null || screen is null)
        {
            return;
        }

        var result = action(sidePanel);
        ShowResult(result);
        if (result.Success && result.ChangedBars.Count == 0)
        {
            // A change that names no bar (a track's name or instrument) can show anywhere: all lines are drawn again.
            screen.SetTracks(screen.ShownTracks.ToList());
            Redraw();
        }
        else
        {
            Finished(result);
        }

        // A box takes the song's value back once it has handed over its text: a refused or tidied entry is put right.
        Application.Current?.Dispatcher.BeginInvoke(DispatcherPriority.Background, RefreshToolbar);
    }

    /// <summary>The Rest button: a chord still held on the MIDI keyboard is entered first, as with the R key.</summary>
    private void RestFromToolbar()
    {
        EnterHeldMidiChord();
        Run(current => current.Rest());
    }

    /// <summary>A toolbar click: runs the change, shows it, and says in plain words when it was refused.</summary>
    private void Run(Func<EditorToolbar, EditResult> action, bool redrawsAll = false)
    {
        EditTiming.Begin("click");
        if (toolbar is null)
        {
            return;
        }

        var cursorBefore = screen?.Cursor.Place;
        var result = action(toolbar);
        ShowResult(result);
        ShowPartNotes(result);

        if (redrawsAll && result.Success)
        {
            screen?.ShowCursor();
            Redraw();
            // Only Undo and Redo draw all again.
            RevealCursorInRoll(includePitches: true);
            return;
        }

        // A button can move the cursor on (Rest, a triplet at the end of the song): the music follows it.
        if (result.Success && cursorBefore is not null && screen?.ShowCursorIfMoved(cursorBefore) == true)
        {
            Redraw();
            return;
        }

        Finished(result);
    }

    private EditResult Finished(EditResult result)
    {
        if (result.Success)
        {
            ShowFrame();
            Application.Current?.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, SettleWindow);
        }

        return result;
    }

    [RelayCommand]
    private void OpenSong()
    {
        string? path = Dialogs.PickSongFile("Open a song", FolderPaths.Clean(folders().SongsFolder));
        if (path is not null)
        {
            OpenPath(path);
        }
    }

    /// <summary>Opens a song file in the Editor (the files panel, the file dialog and a dropped file all come here).</summary>
    public void OpenPath(string path) => OpenPath(path, null);

    /// <summary>
    /// The song is read on a pool thread so the window keeps answering; "Opening..." covers the Editor meanwhile (the old song cannot be edited), and
    /// the song shows when it is ready. <paramref name="whenShown"/> runs after the song showed, never when it did not open.
    /// </summary>
    private void OpenPath(string path, Action? whenShown)
    {
        if (!ConfirmLeave())
        {
            return;
        }

        var (songsFolder, saveFolder) = folders();
        // A second opening makes this one stale; its result is dropped when it arrives.
        int ticket = openings.Begin();
        var leavingScreen = screen;
        int revisionAtStart = leavingScreen?.History.SongRevision ?? 0;
        OpeningText = $"Opening {Path.GetFileName(path)}…";
        // The cover takes the keys and the mouse, so the song left behind must not go on sounding.
        PauseOutOfReach();
        IsOpening = true;
        // Keys held now belong to the song that is left.
        ForgetHeldScoreKeys();
        _ = ReadAndShow(path, FolderPaths.Clean(songsFolder), FolderPaths.Clean(saveFolder), ticket, whenShown, leavingScreen, revisionAtStart);
    }

    private async Task ReadAndShow(string path, string songsFolder, string saveFolder, int ticket, Action? whenShown, EditorScreen? leavingScreen, int revisionAtStart)
    {
        // Copied on the window's thread: the search for the song's old place runs on a pool thread.
        var editor = editorSettings();
        string[] listedSongs = [.. editor.PinnedSongs, .. editor.RecentSongs, .. editor.SongViews.Select(entry => entry.Path)];
        EditorSongResult result;
        try
        {
            result = await Task.Run(() => EditorSongs.Open(path, songsFolder, saveFolder));
        }
        catch (Exception error)
        {
            // EditorSongs.Open answers a reading problem itself; this is the same sentence for anything it did not expect.
            result = new EditorSongResult(null, NoticeNames.About(path, ReadFailures.DescribeAndLog(error, path, Path.GetFileName(path))));
        }

        string? oldPlace = await Task.Run(() => OldPlaceFinder.FindFor(result.Song, listedSongs, songsFolder, saveFolder));
        openings.ShowOrWait(ticket, () => ShowArrived(path, result, oldPlace, whenShown, leavingScreen, revisionAtStart));
    }

    private void ShowArrived(string path, EditorSongResult result, string? oldPlace, Action? whenShown, EditorScreen? leavingScreen, int revisionAtStart)
    {
        IsOpening = false;
        try
        {
            ShowRead(path, result, oldPlace, whenShown, leavingScreen, revisionAtStart);
        }
        catch (Exception error)
        {
            // Nobody awaits this task: the error goes to the window's thread, where the app's normal error handler reports it.
            var captured = ExceptionDispatchInfo.Capture(error);
            Application.Current?.Dispatcher.BeginInvoke(() => captured.Throw());
        }
    }

    private void ShowRead(string path, EditorSongResult result, string? oldPlace, Action? whenShown, EditorScreen? leavingScreen, int revisionAtStart)
    {
        // Changes made to the old song while it was read are asked about again, so they are never lost without a word; a song that was
        // asked about before the read and not changed since is not asked about twice.
        bool changedWhileReading = leavingScreen is not null && ReferenceEquals(screen, leavingScreen) && leavingScreen.History.SongRevision != revisionAtStart;
        if (changedWhileReading && !ConfirmLeave())
        {
            return;
        }

        if (result.Song is null && OfferBackupFor(path))
        {
            whenShown?.Invoke();
            return;
        }

        if (result.Song is null)
        {
            result = result with { Message = EditorSongs.WithOpenSong(result.Message, HasSong ? SongTitle : "") };
        }

        // Before the song is shown: showing it puts the new path into Recent and reads what is kept for it.
        string takenOverLine = oldPlace is not null && result.Song is not null
            ? OldPlaceFinder.TakeOver(editorSettings(), oldPlace, result.Song.FilePath)
            : "";
        Show(result);
        if (takenOverLine.Length > 0)
        {
            // What the opening warned about stays in the same notice.
            var kind = SaveNoticeText.Length > 0 ? SaveNoticeKind : NoticeKind.Info;
            ShowSaveNotice($"{takenOverLine} {SaveNoticeText}".TrimEnd(), kind);
        }

        PerfLog.MemoryMark("Editor opened " + Path.GetFileName(path));
        whenShown?.Invoke();
    }

    /// <summary>A file dropped on the Editor, opened when it is a song file; <paramref name="moreSentence"/> says that other files were left ("" for one file).</summary>
    public void OpenDropped(string path, string moreSentence)
    {
        // A Capella file is opened too: the opening says why it cannot be read and what to do instead.
        string ending = Path.GetExtension(path);
        bool isSong = InputFileTypes.All.Contains(ending, StringComparer.OrdinalIgnoreCase) || ReadFailures.IsCapellaEnding(ending);
        if (!isSong && !TextTabReader.HasTextEnding(path))
        {
            if (BackingAudioFile.IsAudioFile(path))
            {
                AddBackingAudioFile(path);
                ShowDropSentence(moreSentence);
                return;
            }

            // Any other name is told by the file's first bytes. A file that is no song is refused before the question about unsaved changes.
            string refusal = ReadFailures.DroppedRefusal(path);
            if (refusal.Length > 0)
            {
                Message = refusal;
                ShowDropSentence(moreSentence);
                return;
            }
        }

        // Said when the song is there: showing it clears the lines above the music.
        OpenPath(path, () => ShowDropSentence(moreSentence));
    }

    /// <summary>Puts the sentence in front of the notice that stays while the song is worked on.</summary>
    private void ShowDropSentence(string sentence)
    {
        if (sentence.Length == 0)
        {
            return;
        }

        var kind = SaveNoticeText.Length > 0 ? SaveNoticeKind : NoticeKind.Info;
        ShowSaveNotice($"{sentence} {SaveNoticeText}".TrimEnd(), kind);
    }

    /// <summary>Add track (the Track menu, its key, the plus of the Tracks list): the new track comes at the end and gets the cursor.</summary>
    [RelayCommand]
    private void OpenAddTrack()
    {
        if (screen is null || Dialogs.AskNewTrack(screen.Score, HearInWindow) is not { } command)
        {
            return;
        }

        var current = screen;
        RunMenu(new MenuEntry("Add track", Run: () =>
        {
            var result = current.Apply(command);
            if (result.Success)
            {
                current.Cursor.GoToBar(current.Cursor.Bar, current.Score.Tracks.Count - 1);
            }

            return result;
        }));
    }

    [RelayCommand]
    private void NewSong()
    {
        // The question about unsaved changes comes first, as when a song is opened.
        if (!ConfirmLeave())
        {
            return;
        }

        string template = editorSettings().NewSongTemplate;
        var result = Dialogs.AskNewSong(NewSongTitle, editorSettings().NewSongTranscriber, editorSettings().NewSongCopyright, templateStore, ref template);
        // The last template used is the one the list starts on next time; a rename in the window counts also after Cancel.
        if (template != editorSettings().NewSongTemplate)
        {
            editorSettings().NewSongTemplate = template;
            saveSettings();
        }

        if (result is not null)
        {
            // A song still being read would replace this new song when it arrives.
            openings.DropAll();
            IsOpening = false;
            Show(result);
        }
    }

    [RelayCommand]
    private void ZoomIn() => RunWindowAction(EditorAction.ZoomIn);

    [RelayCommand]
    private void ZoomOut() => RunWindowAction(EditorAction.ZoomOut);

    [RelayCommand]
    private void PageUp() => ScrollLines(-ScreenLines());

    [RelayCommand]
    private void PageDown() => ScrollLines(ScreenLines());

    partial void OnIsPageLayoutChanged(bool value)
    {
        var layout = value ? EditorLayout.Page : EditorLayout.HorizontalLine;
        if (screen is null || screen.Layout == layout)
        {
            return;
        }

        screen.SetLayout(layout);
        RememberView();
        Redraw();
    }

    partial void OnHideEmptyStavesChanged(bool value)
    {
        screen?.SetHideEmptyStaves(value);
        var settings = editorSettings();
        if (settings.HideEmptyStaves != value)
        {
            settings.HideEmptyStaves = value;
            saveSettings();
        }

        Redraw();
    }

    /// <summary>
    /// A track was chosen by its name (the track strip, the status line, the roll): the cursor goes to it at the same bar and the music scrolls there.
    /// The roll is not scrolled for a choice made in it (<paramref name="scrollsRoll"/> false), so it stays still under the mouse.
    /// </summary>
    private void GoToTrack(int track, bool scrollsRoll = true, bool scrollsScore = true)
    {
        if (screen is null || track < 0 || track >= screen.Score.Tracks.Count || track == screen.Cursor.Track)
        {
            return;
        }

        Message = "";
        int shownTracksBefore = screen.ShownTracks.Count;
        screen.ActiveTrack = track;
        if (screen.ShownTracks.Count != shownTracksBefore)
        {
            // The cursor went to a hidden track: it is shown again.
            ShowTrackStates();
            UpdateSilentTracks();
            Redraw();
        }

        pointer = null;
        // A track chosen in the roll keeps the place on screen: a score that went to the cursor would take the roll along.
        if (scrollsScore)
        {
            ShowCursorMoveInScore();
        }
        else
        {
            Redraw();
        }

        if (scrollsRoll)
        {
            RevealCursorInRoll();
        }

        // The play line goes on in the new track by itself. A take belongs to the track it began in, so the music starts again, which ends it.
        if (IsTakeRunning)
        {
            PlayFromNewPlace();
        }
    }

    partial void OnScrollValueChanged(int value)
    {
        if (screen is null || isUpdatingScroll)
        {
            return;
        }

        screen.ScrollToBar(value);
        PauseFollowing();
        Redraw();
    }

    partial void OnTopScrollValueChanged(double value)
    {
        if (screen is null || isUpdatingScroll)
        {
            return;
        }

        screen.ScrollInsideLine(value);
        PauseFollowing();
        ShowFrame();
    }

    /// <summary>The line view's upright scroll bar follows the last drawing: there only while the line is higher than the area.</summary>
    private void UpdateTopScroll()
    {
        isUpdatingScroll = true;
        TopScrollMaximum = screen!.TopScrollPixels;
        TopScrollPage = screen.HeightPixels;
        TopScrollValue = screen.TopOffsetPixels;
        ShowsTopScroll = screen.Layout == EditorLayout.HorizontalLine && screen.TopScrollPixels > 0;
        isUpdatingScroll = false;
    }

    partial void OnSideScrollValueChanged(double value)
    {
        if (screen is null || isUpdatingScroll)
        {
            return;
        }

        screen.ScrollSideways(value);
        ShowFrame();
    }

    /// <summary>The sideways scroll bar follows the last drawing: hidden while every line fits the area.</summary>
    private void UpdateSideScroll()
    {
        isUpdatingScroll = true;
        SideScrollMaximum = screen!.SideScrollPixels;
        SideScrollPage = screen.WidthPixels;
        SideScrollValue = screen.SideOffsetPixels;
        ShowsSideScroll = screen.SideScrollPixels > 0;
        isUpdatingScroll = false;
    }

    private void Show(EditorSongResult result)
    {
        ShowResult(result.Message, success: result.Song is not null);
        if (result.Song is null)
        {
            return;
        }

        // A temporary copy gets into Recent only by a save: its folder is soon gone.
        if (result.Song.FilePath.Length > 0 && result.Song.Place != SongPlace.TemporaryCopy)
        {
            RecentSongs.Add(editorSettings(), result.Song.FilePath);
            saveSettings();
            Files.ShowOpened(result.Song.FilePath);
        }

        // Built first: when it cannot be, the song that was open stays whole, with its own file.
        var opened = new EditorScreen(result.Song)
        {
            // The song opens after the tool has finished, so the window is not replaced while the tool still runs.
            PartTarget = new NewPartTarget(() => FolderPaths.Clean(folders().SongsFolder), new SongSaver(),
                path => Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => OpenPath(path))),
            MidiExportTarget = new MidiExportTarget(suggestedName => Dialogs.PickMidiSavePath(ExportMidiTitle, suggestedName, ExportFolder()), new SongSaver(),
                question => Dialogs.Ask(question, "Replace", removesFiles: true),
                path => Files.ReadAgainAfterWriting(Path.GetDirectoryName(path) ?? "")),
            VelocityStep = () => editorSettings().VelocityStep,
            SongPath = () => openSong?.FilePath ?? "",
            LaneClipboard = screen?.LaneClipboard ?? keptLaneValues,
        };
        ForgetHeldScoreKeys();
        ForgetBackups();
        newSongId = Guid.NewGuid().ToString("N");
        StopSound();
        transport?.Dispose();
        screen?.Dispose();
        openSong = result.Song;
        SaveNoticeText = "";
        screen = opened;
        screen.IsScoreHidden = !ShowsScore;
        screen.TrackColoursChanged += OnTrackColoursChanged;
        screen.HasAddedAudio = () => backingEntry is not null;
        screen.ShowsScoreAlone = () => !ShowsRoll;
        transport = new EditorTransport(screen);
        transport.SongChanged += StopSound;
        screen.LoopChanged += OnLoopChanged;
        screen.SwitchLoop = SwitchLoop;
        isLoopBandFocused = false;
        screen.History.Changed += prepareTimer.Stop;
        screen.History.Changed += prepareTimer.Start;
        PianoRoll.SetSong(screen);
        PublishScoreVoice();
        syncedFirstBar = screen.FirstBar;
        PianoRoll.ColoursChanged();
        prepareTimer.Start();
        ApplyPlaySettings();
        mouse = new EditorMouse(screen);
        toolbar = new EditorToolbar(screen);
        keys = new EditorKeyActions(screen, toolbar) { Clipboard = EditorClipboard, ChoosePiece = pieces => PastePieceChooser.Choose(pieces, toolRunner, screen) };
        sidePanel = new EditorSidePanel(screen, toolbar) { SettingsSource = editorSettings };
        menu = new EditorMenu(screen, toolbar, keys, question => Dialogs.Ask(question, "Delete track"), toolRunner, showKitMap: state => Dialogs.AskKitMap(state, Redraw), askBarCount: Dialogs.AskBarCount, askSound: track => Dialogs.AskSound(screen.Score, track, HearInWindow), askEnding: Dialogs.AskEnding);
        songOverview = new SongOverview(screen);
        Overview = songOverview;
        IsGoToOpen = false;
        screen.SetColours(CurrentColours());
        screen.SetViewport((int)viewport.Width, (int)viewport.Height, viewport.Scale);
        ShowNamesOf(result.Song);
        TrackChoices.Clear();
        AddTrackChoicesOf(result.Song.Score);

        screen.Mixer.Changed += (sender, eventArgs) =>
        {
            ShowTrackStates();
            UpdateSilentTracks();
        };
        screen.Mixer.LevelsChanged += SoundTrackLevels;
        ShowSavedView();
        ShowFirstUnsureNote();
        ApplyRememberedView(result.Song.FilePath);
        OnPropertyChanged(nameof(HasSong));
        OnPropertyChanged(nameof(HasNoSong));
        OnPropertyChanged(nameof(ShowsSidePanel));
        RefreshSaveState();
        Redraw();
        StartBackups();
        RestoreBackingAudio(result.Song.FilePath);
        string openingNotice = EditorSongs.OpeningNotice(result.Song);
        if (openingNotice.Length > 0)
        {
            ShowSaveNotice(openingNotice, NoticeKind.Warning);
        }

        if (result.Song.Information.Length > 0)
        {
            ShowNotice(result.Song.Information);
        }
    }

    /// <summary>A Mute or Solo button of the track strip was pressed.</summary>
    private void OnTrackMixerChanged(TrackChoice changed)
    {
        int track = TrackChoices.IndexOf(changed);
        if (screen is null || track < 0)
        {
            return;
        }

        screen.Mixer.SetMuted(track, changed.IsMuted);
        screen.Mixer.SetSoloed(track, changed.IsSoloed);
    }

    /// <summary>A track's volume or pan changed (a drag, an undo, a reset) while the song plays: the player sounds it at once.</summary>
    private void SoundTrackLevels(int track)
    {
        // The keys of a MIDI keyboard carry the track's volume and pan with them.
        PublishScoreVoice();
        PianoRoll.PublishLiveVoice();
        if (screen is null || transport?.IsPlaying != true)
        {
            return;
        }

        foreach (var message in screen.Mixer.LiveMessages(track))
        {
            player.SetChannelController(message.Channel, message.Data1, message.Data2, message.Chunk);
        }
    }

    /// <summary>
    /// A volume or pan slider of the track strip moved. A drag (<see cref="BeginLevelDrag"/> to <see cref="EndLevelDrag"/>) only sounds the value on the way, and its end
    /// is one undo step; a key press or a click on the slider is its own step.
    /// </summary>
    private void OnTrackLevelChanged(TrackChoice changed, bool isVolume)
    {
        int track = TrackChoices.IndexOf(changed);
        if (screen is null || track < 0)
        {
            return;
        }

        if (levelDrag is not null)
        {
            if (isVolume)
            {
                screen.Mixer.SetVolume(track, changed.Volume);
            }
            else
            {
                screen.Mixer.SetPan(track, changed.Pan);
            }

            return;
        }

        // Without a drag this is a key or a click beside the thumb: each one must reach another level.
        var result = Apply(isVolume
            ? new SetTrackVolumeCommand(screen.Mixer, track, screen.Mixer.KeyStepVolume(track, changed.Volume))
            : new SetTrackPanCommand(screen.Mixer, track, screen.Mixer.KeyStepPan(track, changed.Pan)));
        ShowResult(result);
        ShowTrackStates();
    }

    /// <summary>The mouse took a slider thumb of the track strip: what the track has now is what Undo goes back to.</summary>
    public void BeginLevelDrag(TrackChoice choice, bool isVolume)
    {
        int track = TrackChoices.IndexOf(choice);
        if (screen is not null && track >= 0)
        {
            levelDrag = (track, isVolume, screen.Mixer.LevelsOf(track));
        }
    }

    /// <summary>The mouse let go of the slider thumb: the whole drag is one undo step (none when the value is back where it began).</summary>
    public void EndLevelDrag(TrackChoice choice)
    {
        if (levelDrag is not { } drag || screen is null)
        {
            return;
        }

        levelDrag = null;
        if (screen.Mixer.LevelsOf(drag.Track) != drag.Before)
        {
            IEditCommand command = drag.IsVolume
                ? new SetTrackVolumeCommand(screen.Mixer, drag.Track, choice.Volume, drag.Before)
                : new SetTrackPanCommand(screen.Mixer, drag.Track, choice.Pan, drag.Before);
            Message = Apply(command) is { Success: false } result ? result.Message : "";
        }

        ShowTrackStates();
    }

    /// <summary>A hidden track that the cursor went to is shown again: its tick follows.</summary>
    private void ShowTicksOfShownTracks()
    {
        // While a track comes or goes, the list of the strip is made again elsewhere.
        bool isListOfThisSong = TrackChoices.Count == screen!.Score.Tracks.Count;
        if (isListOfThisSong && TrackChoices.Count(choice => choice.IsShown) != screen.ShownTracks.Count)
        {
            ShowTrackStates();
            UpdateSilentTracks();
        }
    }

    /// <summary>The track strip shows which tracks are muted or soloed and which one has the cursor.</summary>
    private void ShowTrackStates()
    {
        if (screen is null)
        {
            return;
        }

        for (int index = 0; index < TrackChoices.Count; index++)
        {
            TrackChoices[index].Sound = AddTrackChoices.SoundNameOf(screen.Score.Tracks[index]);
            TrackChoices[index].Colour = TrackColourBrushes.Of(TrackColours.Of(screen.Score.Tracks[index]));
            TrackChoices[index].ShowState(screen.Mixer.IsMuted(index), screen.Mixer.IsSoloed(index), index == screen.Cursor.Track, screen.ShownTracks.Contains(index),
                screen.Mixer.MaximumVolumePercent(index), screen.Mixer.VolumePercent(index), screen.Mixer.Pan(index));
        }
    }

    /// <summary>A track was given a colour or lost it: the name box of the strip, the overview row and the roll's notes show it.</summary>
    private void OnTrackColoursChanged()
    {
        ShowTrackStates();
        OverviewVersion++;
        PianoRoll.ColoursChanged();
    }

    /// <summary>A click on a track's name in the track strip: the cursor goes to that track at the same bar.</summary>
    [RelayCommand]
    private void ChooseTrack(TrackChoice choice)
    {
        int track = TrackChoices.IndexOf(choice);
        if (track >= 0)
        {
            GoToTrack(track);
        }

        ShowTrackStates();
    }

    /// <summary>The lines of the track menu of a track of the track strip (its "..." button); the cursor goes to that track first.</summary>
    public IReadOnlyList<MenuEntry> TrackMenuOf(TrackChoice choice)
    {
        TakeTypedValue();
        ChooseTrack(choice);
        return menu?.Items(MenuTarget.Track) ?? [];
    }

    private void OnTrackShownChanged(TrackChoice changed)
    {
        var shown = TrackChoices.Select((choice, index) => (choice, index)).Where(pair => pair.choice.IsShown).Select(pair => pair.index).ToList();
        if (shown.Count == 0)
        {
            // Said after the box is back: setting it runs this method once more.
            changed.IsShown = true;
            ShowMessage(StatusLines.LastTrackStays);
            return;
        }

        if (screen is not null)
        {
            int trackBefore = screen.Cursor.Track;
            screen.SetTickedTracks(shown);
            if (screen.Cursor.Track != trackBefore)
            {
                // The cursor's track was unticked: the strip follows the cursor.
                ShowTrackStates();
            }
        }

        UpdateSilentTracks();
        Redraw();
    }

    /// <summary>Mute, Solo or a hidden track changed while playing: those notes stop or come back at once.</summary>
    private void UpdateSilentTracks()
    {
        if (transport?.IsPlaying == true)
        {
            player.SetSilentChunks(transport.SilentChunks());
            ShowNothingHeard();
        }
    }

    /// <summary>While playing: says why no note is heard, and takes that line away when a track is heard again. An added audio file that is heard needs no line.</summary>
    private void ShowNothingHeard()
    {
        if (transport?.IsPlaying != true)
        {
            return;
        }

        bool isAudioHeard = HasBackingAudio && !BackingMuted && BackingVolume > 0;
        string sentence = isAudioHeard ? "" : transport.NothingHeardSentence();
        if (sentence.Length > 0)
        {
            ShowNotice(sentence);
        }
        else if (Message is EditorTransport.EveryTrackMutedSentence or EditorTransport.MutedOrHiddenSentence)
        {
            Message = "";
        }
    }

    private void OnScoreColoursChanged()
    {
        screen?.SetColours(CurrentColours());
        PianoRoll.ColoursChanged();
        Redraw();
    }

    private void SettleWindow()
    {
        if (ShowsScore && screen?.Settle() == true)
        {
            ShowFrame();
        }
    }

    private void Redraw()
    {
        if (screen is null)
        {
            return;
        }

        isDrawingDue = false;
        ShowTicksOfShownTracks();
        TracksText = screen.TracksText;
        ZoomText = $"{Math.Round(screen.Zoom * 100)}%";
        ShowFrame();
        UpdateTopScroll();
        ScrollRollWithScore();
    }

    /// <summary>The scroll bars follow the last drawing, also after an edit that draws only its lines.</summary>
    private void UpdateScrollBars()
    {
        var range = screen!.ScrollRange;
        isUpdatingScroll = true;
        ScrollMaximum = range.LastBar;
        ScrollValue = screen.FirstBar;
        BarsInView = range.BarsInView;
        isUpdatingScroll = false;
        UpdateSideScroll();
    }

    private void ShowFrame()
    {
        if (isMakingFiles)
        {
            isDrawingDue = true;
            return;
        }

        if (ShowsScore)
        {
            DrawPicture();
            mouse?.FollowLines();
        }
        else
        {
            isScoreDue = true;
        }

        songOverview?.RebuildIfSongChanged();
        UpdateScrollBars();
        UpdateOverlay();
    }

    private void DrawPicture()
    {
        using SKBitmap frame = screen!.Draw();
        ShowDrawProblem();
        double dpi = 96 * screen.PixelScale;
        if (bitmap is null || bitmap.PixelWidth != frame.Width || bitmap.PixelHeight != frame.Height || Math.Abs(bitmap.DpiX - dpi) > 0.5)
        {
            bitmap = new WriteableBitmap(frame.Width, frame.Height, dpi, dpi, PixelFormats.Pbgra32, null);
            Picture = bitmap;
        }

        bitmap.WritePixels(new Int32Rect(0, 0, frame.Width, frame.Height), frame.GetPixels(), frame.RowBytes * frame.Height, frame.RowBytes);
    }

    /// <summary>Shows the sentence of a window that could not be drawn in the message line, and takes it away when a window draws again.</summary>
    private void ShowDrawProblem()
    {
        string problem = screen!.DrawProblem;
        if (problem != "")
        {
            Message = problem;
        }
        else if (Message == shownDrawProblem)
        {
            Message = "";
        }

        shownDrawProblem = problem;
    }

    /// <summary>Works the overlay out again from the positions of the last drawn bitmap; the music is not drawn.</summary>
    private void UpdateOverlay()
    {
        // Edit one voice: a new active voice fades other voices, so the music is drawn again (Redraw comes back here).
        if (screen?.IsRedrawDue == true)
        {
            Redraw();
            return;
        }

        RebuildOverlay();
        RefreshToolbar();
        songOverview?.RefreshSelection();
        OverviewVersion++;
        PianoRoll.Update();
    }

    private void RebuildOverlay()
    {
        var loopBars = transport?.LoopBars();
        isLoopBandFocused &= loopBars is not null;
        OverlayShapes = screen is null ? [] : EditorOverlay.Build(screen, mouse?.DragBox, pointer, transport?.Highlight, screen.Review?.UnsureNotes, loopBars, isLoopBandFocused);
        HoverHint = OverlayShapes.FirstOrDefault(shape => shape.Kind == OverlayKind.HoverNote)?.Tip ?? "";
        if (transport?.IsPlaying != true)
        {
            ShowCounter(transport?.CounterAtCursor(PlaySpeedPercent));
            // The cursor may stand where the track has another sound.
            PublishScoreVoice();
            PianoRoll.PublishLiveVoice();
        }
    }

    /// <summary>
    /// The counter right of the play row ("Bar 12 beat 3  1:42"): the bar, beat and real time of the play line while playing, of the cursor while not. The score shows the
    /// tempo of that bar next to it. It follows the speed list: the time is the song's time at the chosen speed.
    /// </summary>
    public string CounterText
    {
        get => counterText;
        private set => SetProperty(ref counterText, value);
    }

    /// <summary>The tempo of the bar at the play line or the cursor ("120 BPM"), shown in the score next to the counter; empty in the roll, which has its own.</summary>
    public string ScoreTempoText
    {
        get => scoreTempoText;
        private set => SetProperty(ref scoreTempoText, value);
    }

    private void ShowCounter(PlayCounter? counter)
    {
        CounterText = counter?.Text ?? "";
        ScoreTempoText = ShowsRoll ? "" : counter?.Tempo ?? "";
    }

    /// <summary>The speed trainer's pass has a new speed: the status line says it (the speed list keeps the speed it was started from).</summary>
    private void ShowTrainerSpeed()
    {
        if (trainer is null || player.SpeedPercent == shownTrainerSpeed)
        {
            return;
        }

        shownTrainerSpeed = player.SpeedPercent;
        ShowNotice(shownTrainerSpeed >= trainer.TopPercent ? $"Speed trainer: {shownTrainerSpeed}%, the top speed. The loop goes on." : $"Speed trainer: {shownTrainerSpeed}%");
    }

    /// <summary>
    /// Speed trainer (Play menu): asks for the top speed, then plays the loop from its start at the speed shown in the speed list, 5 percent faster each pass up to the top.
    /// Looping turns on; the count-in is only before the first pass.
    /// </summary>
    private void OpenSpeedTrainer()
    {
        if (screen is null || transport is null)
        {
            return;
        }

        if (HasBackingAudio)
        {
            // Each pass is faster than the one before, and the audio plays at 100% only.
            ShowNotice(BackingAudioText.SpeedOff);
            return;
        }

        int? top = Dialogs.AskSpeedTrainerTop(editorSettings().SpeedTrainerTopPercent, PlaySpeedPercent);
        if (top is null)
        {
            return;
        }

        editorSettings().SpeedTrainerTopPercent = top.Value;
        saveSettings();
        // Loop goes on without PianoRoll.PrepareLoop, so the trainer never stores a stretch as the song's loop.
        ChangePlaySetting(nameof(PlayLoops), settings => settings.PlayLoops = true);
        var range = transport.TrainerRange(ShowsRoll ? PianoRoll.TimeSelection : null);
        Play(timeSelection: range, withTrainer: new SpeedTrainer(PlaySpeedPercent, top.Value));
    }

    /// <summary>The loop was set, moved or cleared (the Play menu, the right-click menu, the roll's ruler or an edit that moved bars): the band, the roll's flags and a loop that plays follow it.</summary>
    private void OnLoopChanged()
    {
        RebuildOverlay();
        PianoRoll.ShowLoopChange();
        if (PlayLoops)
        {
            RestartIfPlaying();
        }
    }

    /// <summary>The switch Loop goes with "Loop these bars", "Loop selection" and "Clear the loop"; true when it moved.</summary>
    private bool SwitchLoop(bool isOn)
    {
        if (PlayLoops == isOn)
        {
            return false;
        }

        // Not through PlayLoops, which would put the roll's time selection in place of the chosen loop. Going on, the loop that is set
        // next starts the sound again; going off, the music goes on.
        ChangePlaySetting(nameof(PlayLoops), settings => settings.PlayLoops = isOn);
        if (!isOn)
        {
            LeaveLoop();
        }

        return true;
    }

    /// <summary>
    /// Loop was switched off while the music plays: the round that runs goes on without a break. An added audio file cannot follow that, so there the play
    /// starts again.
    /// </summary>
    private void LeaveLoop()
    {
        if (transport?.IsPlaying != true)
        {
            return;
        }

        if (HasBackingAudio)
        {
            RestartIfPlaying();
            return;
        }

        var (wasLooped, until) = transport.EndLoop();
        if (!wasLooped)
        {
            return;
        }

        if (trainer is not null)
        {
            // The trainer ends with its loop, and so does what the status line says of its speed.
            trainer = null;
            Message = "";
        }

        shownTrainerSpeed = 0;
        player.EndLoop(MillisecondsOrNull(until));
        player.ChangeTimeline(transport.SoundNow());
    }

    /// <summary>A click on the loop band above the music focuses it (Esc then clears the loop); true when the click was on the band, so it does nothing else.</summary>
    private bool FocusLoopBandAt(double x, double y)
    {
        bool isOnBand = OverlayShapes.Any(shape => shape.Kind is OverlayKind.LoopBand or OverlayKind.LoopBandFocused && shape.Contains(x, y));
        if (isOnBand != isLoopBandFocused)
        {
            isLoopBandFocused = isOnBand;
            RebuildOverlay();
        }

        return isOnBand;
    }

    /// <summary>The person's keys changed: the texts made here that show a key are made again.</summary>
    private void ShowChangedKeys(object? sender, EventArgs eventArgs)
    {
        OnPropertyChanged(nameof(SpeedTip));
        RefreshToolbar();
    }

    /// <summary>Shows the song's state in the toggles, the undo and redo buttons and the status line.</summary>
    private void RefreshToolbar()
    {
        if (screen is null || toolbar is null)
        {
            return;
        }

        var history = screen.History;
        ShowStatus();
        // The shown names are copies: a new title or a new file name changes them.
        ShowNamesOf(openSong!);
        HasUnsavedChanges = toolbar.HasUnsavedChanges;
        CanUndo = history.UndoSteps > 0;
        CanRedo = history.RedoSteps > 0;
        UndoTip = CanUndo ? $"{history.UndoText} ({EditorKeys.ShortcutOf(EditorAction.Undo)})" : EditorKeys.WithKey("Nothing to undo", EditorAction.Undo);
        RedoTip = CanRedo ? $"{history.RedoText} ({EditorKeys.ShortcutOf(EditorAction.Redo)})" : EditorKeys.WithKey("Nothing to redo", EditorAction.Redo);
        LengthChoices.Concat(MarkChoices).Concat(VoiceChoices).ToList().ForEach(choice => choice.Refresh());
        OnPropertyChanged(nameof(TypingIndex));
        OnPropertyChanged(nameof(SelectModeIndex));
        SidePanel.Show(sidePanel);
        RefreshReview();
        RefreshTrackChoices();
        RefreshPanes();
        PublishScoreVoice();
    }

    /// <summary>
    /// Keeps the track check boxes as the song's track list is: a track added, deleted or renamed (by a command, or by its
    /// undo) shows at once. After a changed number of tracks the ticks are filled from the screen, which kept them with their tracks.
    /// </summary>
    private void RefreshTrackChoices()
    {
        if (screen is null)
        {
            return;
        }

        var tracks = screen.Score.Tracks;
        if (TrackChoices.Count == tracks.Count)
        {
            var shownNames = ShownTrackNames.Of(screen.Score);
            for (int index = 0; index < tracks.Count; index++)
            {
                TrackChoices[index].Rename(tracks[index].Name, shownNames[index]);
            }

            ShowTrackStates();
            return;
        }

        TrackChoices.Clear();
        AddTrackChoicesOf(screen.Score);
        ShowTrackStates();
        UpdateSilentTracks();
        Redraw();
    }

    private void AddTrackChoicesOf(AlphaTab.Model.Score score)
    {
        foreach (var (track, shownName) in score.Tracks.Zip(ShownTrackNames.Of(score)))
        {
            TrackChoices.Add(new TrackChoice(track.Name, shownName, OnTrackShownChanged, OnTrackMixerChanged, OnTrackLevelChanged) { Sound = AddTrackChoices.SoundNameOf(track) });
        }
    }

    /// <summary>The names at the top of the Editor and in the window's title: the title of the music, where its file lives and the file itself.</summary>
    private void ShowNamesOf(EditorSong song)
    {
        ShownFilePath = song.FilePath;
        FileLocation = PlaceName(song.Place);
        SongTitle = TitleOf(song);
    }

    /// <summary>The song's own title; a song without one (a song made from audio has none) shows its file name, a new song "Untitled".</summary>
    private static string TitleOf(EditorSong song)
    {
        if (!string.IsNullOrWhiteSpace(song.Score.Title))
        {
            return song.Score.Title;
        }

        return song.FilePath.Length > 0 ? Path.GetFileNameWithoutExtension(song.FilePath) : NewSongTitle;
    }

    private static string PlaceName(SongPlace place) => place switch
    {
        SongPlace.SongsFolder => "Your songs",
        SongPlace.SaveFolder => "Made by ScoreShaper",
        SongPlace.Elsewhere => "Other folder",
        SongPlace.TemporaryCopy => "Temporary copy",
        _ => "New song",
    };

    // ----- Saving (EditorSaving has the questions and the decisions; SongSaver writes the file) -----

    private const string SaveCopyTitle = "Save a copy";
    private const string SaveAsTitle = "Save as";
    private const string ExportMidiTitle = "Export selection MIDI";

    /// <summary>The song as opened or last saved: its file and where it lives. Null when no song is open.</summary>
    private EditorSong? openSong;

    /// <summary>Save, Save as and Save a copy work when a song is open, and never in the Demo (BR-003).</summary>
    public bool CanSave => screen is not null && !ProductInfo.IsDemo;

    // Not in CanSave: the question before a song is left must still be able to save it while the next one is read.
    private bool CanSaveByCommand => CanSave && !IsOpening;

    /// <summary>The Demo Editor's line and its Buy button show while a song is open.</summary>
    public bool ShowsDemoLine => screen is not null && ProductInfo.IsDemo;

    public static string DemoLine => EditorSaving.DemoLine;

    public static string SaveToolTip => EditorKeys.WithKey("Save the song", EditorAction.Save);

    /// <summary>What the last save said, in an InfoBar: "Saved Song.gp." or the plain sentence of SongSaver; "" when there is nothing to say.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSaveNotice))]
    private string saveNoticeText = "";

    [ObservableProperty]
    private NoticeKind saveNoticeKind = NoticeKind.Success;

    public bool HasSaveNotice => SaveNoticeText.Length > 0;

    // The "Saved Song.gp." part of the notice of the last save, which stops being true at the first change; "" for any other notice.
    private string savedSentence = "";

    partial void OnHasUnsavedChangesChanged(bool value)
    {
        if (!value)
        {
            return;
        }

        bool isPassing = SaveNoticeKind is NoticeKind.Success or NoticeKind.Info;
        string left = StatusLines.SaveNoticeAfterChange(SaveNoticeText, savedSentence, isPassing);
        if (left == SaveNoticeText)
        {
            return;
        }

        savedSentence = "";
        SaveNoticeFolder = "";
        SaveNoticeText = left;
    }

    [RelayCommand]
    private void DismissSaveNotice() => SaveNoticeText = "";

    /// <summary>Save (Ctrl+S): over the song's own file after the question; a new song or another file type asks for a file first.</summary>
    [RelayCommand(CanExecute = nameof(CanSaveByCommand))]
    private void Save() => SaveTo(EditorSaving.PlainSavePath(openSong), isCopy: false);

    /// <summary>Save as: a new file (Guitar Pro or MIDI); the Editor goes on with it.</summary>
    [RelayCommand(CanExecute = nameof(CanSaveByCommand))]
    private void SaveAs() => ChooseFileAndSave(isCopy: false);

    /// <summary>Save a copy: a new file, while the Editor stays on the song it has.</summary>
    [RelayCommand(CanExecute = nameof(CanSaveByCommand))]
    private void SaveCopy() => ChooseFileAndSave(isCopy: true);

    /// <summary>
    /// Before a window that shows its change opens: a running take and waiting taps become undo steps of their own, so that window's
    /// Cancel takes back only what it showed.
    /// </summary>
    private void FinishWhatIsWaiting()
    {
        PianoRoll.FinishRecordingNow();
        FinishScoreTakeNow();
        PianoRoll.SetPendingTapsNow();
    }

    /// <summary>Before the song goes away (another song, New, closing): true when it may go on (<see cref="EditorSaveFlow.ConfirmLeave"/>).</summary>
    public bool ConfirmLeave() => ConfirmLeave(EditorLeaving.SongGoesAway);

    /// <summary>The same for any way of leaving the Editor; only a song that goes away is asked about.</summary>
    public bool ConfirmLeave(EditorLeaving leaving)
    {
        // A change that a window only shows is not accepted; taken back first, as it is taken back by its number of steps.
        screen?.ShownChange?.TakeBack();
        // A take still being recorded becomes part of the song first, so the question below covers it.
        PianoRoll.FinishRecordingNow();
        FinishScoreTakeNow();
        return !EditorSaving.AsksBeforeLeaving(leaving) || AskWithCopyFirst(() => SaveFlow().ConfirmLeave(
            () => screen is not null && openSong is not null && toolbar?.HasUnsavedChanges == true, EditorSaving.PlainSavePath(openSong), SongTitle));
    }

    /// <summary>Windows ends the session: the same question, with a backup copy started before it, as it may never be answered.</summary>
    public bool ConfirmLeaveAtSessionEnd()
    {
        isWindowsEnding = true;
        try
        {
            return ConfirmLeave();
        }
        finally
        {
            isWindowsEnding = false;
        }
    }

    /// <summary>Windows ends the session and every question about leaving was answered with yes: this session's backup copies go, as at a close.</summary>
    public void RemoveCopiesOnLeaving() => ForgetBackups();

    private void RefreshSaveState()
    {
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(ShowsDemoLine));
        SaveCommand.NotifyCanExecuteChanged();
        SaveAsCommand.NotifyCanExecuteChanged();
        SaveCopyCommand.NotifyCanExecuteChanged();
        RefreshFileCommands();
    }

    /// <summary>Set by the view: hands a value still being typed in a side-panel box to the song, so a save holds it.</summary>
    public Action? CommitPendingInput { get; set; }

    /// <summary>The open song with a value still being typed in the side panel taken in: whatever writes the song starts from this.</summary>
    private EditorScreen? SongReadyToWrite()
    {
        TakeTypedValue();
        return screen;
    }

    /// <summary>Hands a typed value to the song before anything can move the cursor or the bars away from the place it was typed for.</summary>
    private void TakeTypedValue() => CommitPendingInput?.Invoke();

    private bool SaveTo(string path, bool isCopy) => SaveFlow().SaveTo(path, isCopy);

    private bool ChooseFileAndSave(bool isCopy) => SaveFlow().ChooseFileAndSave(isCopy);

    private EditorSaveFlow SaveFlow() => new(new WindowSaveSteps(this), ProductInfo.IsDemo, openings: openings);

    private static bool IsMidiFile(string path) => Path.GetExtension(path).Equals(MidiWriter.Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>Where the Save as and export windows start (<see cref="EditorSaving.StartFolder"/>).</summary>
    private string ExportFolder() => EditorSaving.StartFolder(
        openSong, FolderPaths.Clean(folders().SongsFolder), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));

    /// <summary>Writes the song (SongSaver checks the file it wrote and moves an old file to the Recycle Bin) and says so in the InfoBar.</summary>
    private bool Write(string path, bool isCopy, bool isPicked)
    {
        // Save a copy onto the song's own file is a save of the song.
        isCopy = isCopy && !EditorSaving.IsOwnFile(path, openSong!.FilePath);
        // The question said "for good" when the drive has no Recycle Bin, so an answer of Save over it is that agreement.
        var options = new SaveOptions(ConfirmedForGood: !RecycleBin.HasRecycleBin(path), AudioCheck: screen!.Review?.Check);
        // The Guitar Pro save rounds the notes for a moment; a sound being written on a pool thread may see that, so the gate tells it to start again (no wait).
        screen!.History.ReadGate.MarkTouched();
        string problem = new SongSaver().Save(screen!.Score, path, options, out string roundedWarning);
        if (problem.Length > 0)
        {
            ShowSaveNotice(problem, NoticeKind.Error);
            return false;
        }

        // Read before the Editor moves on to the new file.
        string openedPath = openSong!.FilePath;
        string lost = EditorSaving.LostFromOpenedFile(openedPath, path);
        var (songsFolder, saveFolder) = folders();
        var saved = EditorSaving.Saved(openedPath, path, isCopy, isPicked, FolderPaths.Clean(songsFolder), FolderPaths.Clean(saveFolder));
        KeepBackingAudioFor(openedPath, path);
        if (!isCopy)
        {
            // The copies made here (a new song's are named by its id) and all of the file saved over go; the saved file has everything.
            RemoveBackups();
            backups.RemoveFor(path);
            openSong = SongSaver.MovedTo(openSong!, path, FolderPaths.Clean(songsFolder), FolderPaths.Clean(saveFolder));
            ShowNamesOf(openSong);
            RefreshFileCommands();
            screen.History.MarkSaved();
            screen.Review?.Saved();
            RecentSongs.Add(editorSettings(), path);
            // The view goes with the new file name (a new song had none, Save as gives another one).
            RememberViewOfOpenSong();
            saveSettings();
            Files.ShowRecent();
            RefreshToolbar();
        }

        openSong = SongSaver.StampedAfterWrite(openSong!, path);
        // One notice per save: what a Guitar Pro save rounded or could not keep follows the saved line.
        bool isWarning = roundedWarning.Length > 0 || lost.Length > 0;
        ShowSaveNotice(EditorSaving.SavedNotice(saved.Line, roundedWarning, lost), isWarning ? NoticeKind.Warning : NoticeKind.Success);
        SaveNoticeFolder = saved.Folder;
        savedSentence = saved.Line;
        // A save into a listed folder was read already when its folder was named above.
        if (!isCopy && !Files.Lists(saved.Folder))
        {
            _ = Files.RefreshAsync();
        }

        return true;
    }

    // Every save and export names its folder here, also one that wrote a copy or a new file beside the songs.
    partial void OnSaveNoticeFolderChanged(string value) => Files.ReadAgainAfterWriting(value);

    /// <summary>What <see cref="EditorSaveFlow"/> asks of this window.</summary>
    private sealed class WindowSaveSteps(EditorViewModel editor) : ISaveSteps
    {
        public bool Ask(string question, string actionText) => Dialogs.Ask(question, actionText);

        public ThreeWayChoice AskThreeWay(string question, string firstText, string secondText) => Dialogs.AskThreeWay(question, firstText, secondText);

        public string? PickSavePath(bool isCopy, string refusedPath)
        {
            if (editor.screen is null || editor.openSong is not { } song || !editor.CanSave)
            {
                return null;
            }

            string suggestedName = EditorSaving.SuggestedName(song.FilePath, editor.SongTitle, isCopy);
            string startFolder = editor.ExportFolder();
            // "Save as a new song" must not suggest the file that was just turned down.
            if (refusedPath.Length > 0)
            {
                suggestedName = EditorSaving.NextFreeName(refusedPath, File.Exists);
                startFolder = Path.GetDirectoryName(refusedPath) ?? "";
            }

            return Dialogs.PickSavePath(isCopy ? SaveCopyTitle : SaveAsTitle, suggestedName, startFolder);
        }

        public bool SongIsReady() => editor.screen is not null && editor.openSong is not null && editor.SongReadyToWrite() is not null;

        public string WarnBeforeSave(string path)
        {
            // A Guitar Pro save rounds MIDI-only values, a MIDI file has no room for many marks.
            var score = editor.screen!.Score;
            string warning = IsMidiFile(path) ? MidiSaveLosses.Sentence(score) : NotePerformances.RoundingWarning(score);
            if (warning.Length > 0)
            {
                editor.ShowSaveNotice(warning, NoticeKind.Warning);
            }

            return warning;
        }

        public void WithdrawWarning(string warning)
        {
            if (editor.SaveNoticeText == warning)
            {
                editor.SaveNoticeText = "";
            }
        }

        public (string SongsFolder, string SaveFolder) Folders => editor.folders();

        public (string Path, FileStamp? Stamp) OpenFile => (editor.OpenFilePath, editor.openSong?.Stamp);

        public bool Write(string path, bool isCopy, bool isPicked) => editor.Write(path, isCopy, isPicked);
    }

    private void ShowSaveNotice(string text, NoticeKind kind)
    {
        SaveNoticeKind = kind;
        // Emptied first, so the same sentence after a second save is spoken again.
        SaveNoticeText = "";
        SaveNoticeText = text;
        SaveNoticeFolder = "";
        savedSentence = "";
    }

    // ----- Play from the cursor (EditorTransport has the logic; the sound is SongPlayer, the same player as the results table) -----

    /// <summary>The '...' menu choices, saved with the other Editor settings: the play line as a highlighted bar, hearing entered notes, muting hidden tracks.</summary>
    public bool IsBarPlayLine
    {
        get => editorSettings().PlayLineIsBar;
        set => ChangePlaySetting(nameof(IsBarPlayLine), settings => settings.PlayLineIsBar = value);
    }

    public bool HearsEnteredNotes
    {
        get => editorSettings().HearEnteredNotes;
        set => ChangePlaySetting(nameof(HearsEnteredNotes), settings => settings.HearEnteredNotes = value);
    }

    public bool MutesHiddenTracks
    {
        get => editorSettings().MuteHiddenTracks;
        set => ChangePlaySetting(nameof(MutesHiddenTracks), settings => settings.MuteHiddenTracks = value);
    }

    /// <summary>The song plays with its repeats and jumps as written (on by default); off, it plays straight through, each bar once (More menu, Play repeats). A change while playing starts the sound again.</summary>
    public bool PlayRepeats
    {
        get => editorSettings().PlayRepeats;
        set => ChangePlaySetting(nameof(PlayRepeats), settings => settings.PlayRepeats = value, restarts: true);
    }

    public const string PlayRepeatsToolTip = "Play repeats: play the repeats and jumps as written. Off, the song plays straight through, each bar once.";

    /// <summary>Playing goes round: the loop set with Loop these bars, else the whole song; Play selection loops the selection.</summary>
    public bool PlayLoops
    {
        get => editorSettings().PlayLoops;
        set
        {
            if (value && !editorSettings().PlayLoops && ShowsRoll)
            {
                PianoRoll.PrepareLoop();
            }

            ChangePlaySetting(nameof(PlayLoops), settings => settings.PlayLoops = value, restarts: value);
            if (!value)
            {
                LeaveLoop();
            }
        }
    }

    public bool HasMetronome
    {
        get => editorSettings().Metronome;
        set => ChangePlaySetting(nameof(HasMetronome), settings => settings.Metronome = value);
    }

    /// <summary>How loud the metronome and the count-in click, in percent of the usual click (0 to 100).</summary>
    public int MetronomeVolumePercent
    {
        get => Math.Clamp(editorSettings().MetronomeVolumePercent, ClickTrack.SilentVolumePercent, ClickTrack.LoudestVolumePercent);
        set => ChangePlaySetting(nameof(MetronomeVolumePercent), settings => settings.MetronomeVolumePercent = value);
    }

    public const string MetronomeVolumeToolTip = "Metronome volume: how loud the metronome and the count-in click.";

    /// <summary>The sound of the metronome and the count-in (the More menu's Metronome sound list); a change while playing is heard at once.</summary>
    public ClickSound MetronomeSound
    {
        get => Enum.IsDefined(editorSettings().MetronomeSound) ? editorSettings().MetronomeSound : ClickSound.Click;
        set => ChangePlaySetting(nameof(MetronomeSound), settings => settings.MetronomeSound = value);
    }

    public const string MetronomeSoundToolTip = "Metronome sound: the sound of the metronome and the count-in clicks.";

    public bool HasCountIn
    {
        get => editorSettings().CountIn;
        set => ChangePlaySetting(nameof(HasCountIn), settings => settings.CountIn = value);
    }

    /// <summary>The beat dot of the play row is there while the Metronome or the Count-in is on (no switch of its own).</summary>
    public bool ShowsBeatDot => HasMetronome || HasCountIn;

    /// <summary>What the beat dot shows now: lit on a beat, brighter on the first beat of a bar; follows the clicks even when their volume is Off.</summary>
    public ClickBeat BeatDot
    {
        get => beatDot;
        private set
        {
            if (beatDot != value)
            {
                beatDot = value;
                OnPropertyChanged();
            }
        }
    }

    public const string BeatDotToolTip = "Beat dot: lights on every beat of the metronome and the count-in, brighter on the first beat of a bar.";

    /// <summary>How many bars the count-in clicks, 1 or 2 (applies from the next Play).</summary>
    public int CountInBars
    {
        get => ClickSounds.CountInBarsOf(editorSettings().CountInBars);
        set => ChangePlaySetting(nameof(CountInBars), settings => settings.CountInBars = ClickSounds.CountInBarsOf(value));
    }

    public const string CountInBarsToolTip = "Count-in length: how many bars of clicks come before the music.";

    /// <summary>The speed choices: the same list as the Start area's Now playing bar.</summary>
    public static IReadOnlyList<int> SpeedChoices => PlaybackSpeeds.Choices;

    /// <summary>The speed the Editor plays at, in percent of the song's tempo; a change while playing goes on without a jump.</summary>
    public int PlaySpeedPercent
    {
        get => BackingAudioRead.ShownSpeed(HasBackingAudio, playStartedBeforeAudio,
            Math.Clamp(editorSettings().PlaySpeedPercent, PlaybackEngine.SlowestSpeedPercent, PlaybackEngine.FastestSpeedPercent));
        set
        {
            if (HasBackingAudio)
            {
                // The audio plays at 100% only: the list is off, and the box goes back to what it shows.
                OnPropertyChanged();
                return;
            }

            // A take is timed at one speed: a change while recording ends it, with what was played kept.
            PianoRoll.PlaybackRestarted();
            ScorePlaybackRestarted();
            player.SetRunsUntilStopped(false); // the sound goes on without the take, so it ends with the music again
            trainer = null; // a speed chosen by hand ends the speed trainer (the engine drops it in SetSpeed)
            ChangePlaySetting(nameof(PlaySpeedPercent), settings => settings.PlaySpeedPercent = value);
            player.SetSpeed(PlaySpeedPercent);
        }
    }

    /// <summary>The play line is drawn this much later than the notes are sent, for sound that reaches the ears late.</summary>
    public int LineDelayMilliseconds
    {
        get => Math.Clamp(editorSettings().LineDelayMilliseconds, 0, EditorMenuBar.MostLineDelay);
        set => ChangePlaySetting(nameof(LineDelayMilliseconds), settings => settings.LineDelayMilliseconds = value);
    }

    public const string LineDelayToolTip = "Play line later: when the line runs ahead of the sound you hear, draw it later.";

    public static string LoopToolTip => EditorKeys.WithKey("Loop: play the loop you set, or the whole song, again and again. Play selection loops the selection", EditorAction.ToggleLoop);

    public static string MetronomeToolTip => EditorKeys.WithKey("Metronome: a click on every beat while playing", EditorAction.ToggleMetronome);

    public static string CountInToolTip => EditorKeys.WithKey("Count-in: one or two bars of clicks before the music", EditorAction.ToggleCountIn);

    public static string SpeedToolTip => $"Speed of playing, in percent of the song's tempo ({EditorKeys.ShortcutOf(EditorAction.SlowerPlay)} slower, {EditorKeys.ShortcutOf(EditorAction.FasterPlay)} faster)";

    public string PlayButtonText => transport?.IsPlaying == true ? "Pause" : "Play";

    /// <summary>True while the song sounds; the results page waits with its memory clean-up.</summary>
    public bool IsSongPlaying => transport?.IsPlaying == true;

    /// <summary>The Follow button shows while the user's scrolling has stopped the window from following the play line.</summary>
    public bool ShowsFollowButton => transport is { IsPlaying: true, IsFollowPaused: true };

    public static string PlayToolTip => EditorKeys.WithKey("Play from the cursor, or pause", EditorAction.PlayPause);

    public static string StopToolTip => EditorKeys.WithKey("Stop and go back to where playing began", EditorAction.StopPlay);

    [RelayCommand]
    private void PlayPause()
    {
        if (transport?.IsPlaying == true)
        {
            PauseByPerson();
            return;
        }

        Play(atLoopStart: true);
    }

    /// <summary>
    /// The Editor goes out of reach (another area opened, or the next song is being read): the song stops sounding where it is, as Pause does, so nothing plays that
    /// the user cannot stop.
    /// </summary>
    public void PauseOutOfReach()
    {
        if (transport?.IsPlaying == true)
        {
            PauseByPerson();
        }
    }

    /// <summary>The person ended the sound where it is: a note clicked before is let go when the music went on to another place.</summary>
    private void PauseByPerson()
    {
        // The piano roll keeps its chosen notes.
        if (!ShowsRoll)
        {
            screen?.LetGoOfOneBeatElsewhere();
        }

        EndSound(backToStart: false);
    }

    [RelayCommand]
    private void StopPlay() => EndSound(backToStart: true);

    [RelayCommand]
    private void MovePlay(PlayStep step)
    {
        Message = "";
        transport?.Step(step);
        ShowCursorMove();
        PlayFromNewPlace();
    }

    [RelayCommand]
    private void FollowPlay()
    {
        // While nothing plays there is no play line to follow: the place of the cursor is shown again, in the score and in the roll.
        if (screen is not null && transport?.IsPlaying == false)
        {
            ShowCursorMove();
            return;
        }

        transport?.ResumeFollowing();
        OnPropertyChanged(nameof(ShowsFollowButton));
        if (transport?.Follow() == true)
        {
            Redraw();
        }
    }

    private void RunPlayKey(EditorAction action)
    {
        if (action == EditorAction.PlayPause)
        {
            PlayPause();
            return;
        }

        EndSound(backToStart: true);
    }

    private void ChangePlaySetting(string name, Action<EditorSettings> change, bool restarts = false)
    {
        change(editorSettings());
        saveSettings();
        OnPropertyChanged(name);
        if (name is nameof(HasMetronome) or nameof(HasCountIn))
        {
            OnPropertyChanged(nameof(ShowsBeatDot));
        }

        ApplyPlaySettings();
        RebuildOverlay();
        if (name == nameof(PlayRepeats))
        {
            // The times of the bars change with the repeats: the waveform strip is placed again.
            RequestWaveformBars();
        }

        if (restarts)
        {
            RestartIfPlaying();
        }
        else if (transport?.IsPlaying == true && name is nameof(HasMetronome) or nameof(MetronomeVolumePercent) or nameof(MetronomeSound))
        {
            player.ChangeTimeline(transport.SoundNow());
        }
    }

    /// <summary>Slower or faster by one choice of the speed list.</summary>
    private void StepSpeed(int steps)
    {
        if (HasBackingAudio)
        {
            ShowNotice(BackingAudioText.SpeedOff);
            return;
        }

        // While the trainer runs the heard speed is not the one of the list.
        int heardPercent = PlaybackSpeeds.SteppedFrom(trainer is not null, player.SpeedPercent, PlaySpeedPercent);
        PlaySpeedPercent = PlaybackSpeeds.Step(heardPercent, steps);
        SayAnswer(PlaySettingWords.Speed(PlaySpeedPercent));
    }

    private void ApplyPlaySettings()
    {
        if (transport is null)
        {
            return;
        }

        var settings = editorSettings();
        transport.LineStyle = settings.PlayLineIsBar ? PlayLineStyle.Bar : PlayLineStyle.Line;
        transport.HearsEntries = settings.HearEnteredNotes;
        transport.MutesHiddenTracks = settings.MuteHiddenTracks;
        transport.Loops = settings.PlayLoops;
        transport.PlaysRepeats = settings.PlayRepeats;
        transport.HasMetronome = settings.Metronome;
        transport.MetronomeVolumePercent = MetronomeVolumePercent;
        transport.MetronomeSound = MetronomeSound;
        transport.HasCountIn = settings.CountIn;
        transport.CountInBars = CountInBars;
        player.LineDelayMilliseconds = LineDelayMilliseconds;
        UpdateSilentTracks();
    }

    /// <summary>
    /// Starts the sound at the cursor, or plays only the selection (again when it already plays: a click or a step then restarts it there).
    /// With the piano roll shown and looping on, it loops the roll's loop and starts at its start when <paramref name="atLoopStart"/> (FR-M29);
    /// <paramref name="timeSelection"/> plays that stretch of the roll's ruler (FR-M02). With <paramref name="atCursor"/> the sound starts exactly at the cursor, not at the
    /// first note that is heard (Play from bar). <paramref name="continues"/> is the same play again after an edit, so Stop keeps its start.
    /// <paramref name="startsAgain"/> is the play that runs, started again after a change: it goes on from the cursor.
    /// With <paramref name="keepsMessage"/> the music starts again for another action, whose sentence stays unless there is a problem to tell.
    /// </summary>
    private void Play(
        bool selectionOnly = false, bool atLoopStart = false, RollTimeRange? timeSelection = null, bool atCursor = false, SpeedTrainer? withTrainer = null,
        bool fromCursorInStretch = false, bool continues = false, bool startsAgain = false, bool keepsMessage = false)
    {
        if (transport is null)
        {
            return;
        }

        // Any other play (a step, a click, a changed setting) ends the speed trainer: only its own start has it.
        trainer = withTrainer;
        shownTrainerSpeed = 0;

        PerfLog.PlayRequested(selectionOnly ? "Editor play selection" : "Editor play");

        // A take belongs to one play from its start: playing again from another place ends it, with what was played kept.
        if (!isStartingRecording)
        {
            PianoRoll.PlaybackRestarted();
            ScorePlaybackRestarted();
        }

        player.Stop();
        backingPlayer.Stop();
        var (start, problem) = BeginPlay(transport, selectionOnly, atLoopStart, timeSelection, atCursor, fromCursorInStretch, continues, startsAgain);
        if (StatusLines.PlayWrites(problem, keepsMessage))
        {
            ShowMessage(problem);
        }

        if (start is null)
        {
            transport.Pause();
            playTimer.Stop();
            ShowPlayState();
            ShowSpokenPlace();
            return;
        }

        lastPlayStart = start;
        // The audio output is opened now and starts when the song's sound does, so both begin together (the count-in comes first).
        var startAudio = PrepareBackingAudio(start);
        playStartedBeforeAudio = startAudio is null && !HasBackingAudio;
        OnPropertyChanged(nameof(PlaySpeedPercent));
        player.Play(start.Sound, TimeSpan.FromMilliseconds(start.Milliseconds), start.SilentChunks, MillisecondsOrNull(start.Loop?.Start), MillisecondsOrNull(start.Loop?.End),
            PlaySpeedPercent, MillisecondsOrNull(start.Until), start.CountIn, trainer, startAudio, start.EndOfMusic);
        ShowNothingHeard();
        playTimer.Start();
        ShowPlayState();
        ShowSpokenPlace();
    }

    private (PlayStart? Start, string Problem) BeginPlay(
        EditorTransport started, bool selectionOnly, bool atLoopStart, RollTimeRange? timeSelection, bool atCursor, bool fromCursorInStretch, bool continues,
        bool startsAgain)
    {
        if (timeSelection is not null)
        {
            return started.BeginTicks(timeSelection, started.Loops, fromRangeStart: !fromCursorInStretch, isTimeSelection: true, continues: continues);
        }

        // The loop set with Loop these bars is the same one in the score and in the roll; the roll adds the whole song when looping is on and no flags are set.
        var loop = ShowsRoll ? PianoRoll.EffectiveLoop() : started.LoopToPlay();
        if (!selectionOnly && started.Loops && loop is not null)
        {
            return started.BeginTicks(loop, loops: true, fromRangeStart: atLoopStart, playsFromCursor: atCursor, continues: continues);
        }

        // A recording added to the song may be heard before the first note, so nothing is skipped then.
        bool skipsSilence = ShowsRoll && !atCursor && !startsAgain && !HasBackingAudio;
        return started.Begin(selectionOnly, fromFirstNote: skipsSilence, continues: continues);
    }

    private static TimeSpan? MillisecondsOrNull(double? milliseconds) => milliseconds is { } value ? TimeSpan.FromMilliseconds(value) : null;

    /// <summary>A setting changed (or the loop, or the added audio): the same kind of play starts again.</summary>
    private void RestartIfPlaying() => PlayAgain(hasMoved: false);

    /// <summary>The cursor was moved: playing that goes on starts from the new place.</summary>
    private void PlayFromNewPlace() => PlayAgain(hasMoved: true);

    private void PlayAgain(bool hasMoved)
    {
        if (transport?.IsPlaying == true)
        {
            var again = transport.PlayAfter(hasMoved);
            // A changed setting goes on with the same play; a move of the cursor is a new one, so the view follows it.
            Play(again.SelectionOnly, timeSelection: again.TimeSelection, continues: !hasMoved, keepsMessage: !hasMoved, atCursor: again.AtCursor, startsAgain: true);
        }
    }

    /// <summary>The sound stops; the cursor stays (pause) or goes back to where playing began (stop, and the end of the song).</summary>
    private void EndSound(bool backToStart)
    {
        StopSound();
        if (backToStart)
        {
            transport?.Stop();
            Message = "";
        }
        else if (trainer is not null)
        {
            // The trainer's percent speaks of a play that has stopped.
            Message = "";
        }

        ShowCursorMove();
        ShowSpokenPlace();
    }

    /// <summary>The status line's spoken sentence follows playing: nothing while it plays, the cursor's place once at pause or stop.</summary>
    private void ShowSpokenPlace()
    {
        ShowStatus();
    }

    private void ShowStatus()
    {
        if (toolbar is null)
        {
            return;
        }

        // A key pressed twice can have the same answer: the line is emptied first, so it is spoken once more.
        if (toolbar.TakeNewAnswer())
        {
            Status = Status with { Spoken = "" };
        }

        Status = toolbar.Status(transport?.IsPlaying == true);
    }

    /// <summary>Speaks what a key of the window did, through the status line's hidden live text.</summary>
    private void SayAnswer(string sentence)
    {
        if (toolbar is null)
        {
            return;
        }

        toolbar.Answer(sentence);
        ShowStatus();
    }

    /// <summary>Stops the sound and the timer without touching the cursor (a song change, closing the song).</summary>
    private void StopSound()
    {
        playTimer.Stop();
        player.Stop();
        backingPlayer.Stop();
        transport?.Pause();
        ShowPlayState();
    }

    private void ShowPlayState()
    {
        if (transport?.IsPlaying != true)
        {
            BeatDot = ClickBeat.None;
            PianoRoll.ShowPlayLine(null, follows: false);
            PianoRoll.PlaybackStopped();
            ScorePlaybackStopped();
            // The speed goes back to 100% when the play that started without the audio ends.
            playStartedBeforeAudio = false;
            OnPropertyChanged(nameof(PlaySpeedPercent));
        }

        OnPropertyChanged(nameof(PlayButtonText));
        OnPropertyChanged(nameof(ShowsFollowButton));
        RebuildOverlay();
        KeepScreenOn();
    }

    /// <summary>The screen stays on while a song plays where it can be seen.</summary>
    private void KeepScreenOn() => StayAwake.Wishes.WantScreen(transport?.IsPlaying == true && !IsHiddenFromView);

    private void OnSoundFinished(string problem)
    {
        // A take that loses the sound says why in front of its count of notes; it is ended here, before the stop below ends it without a word.
        string takeReason = TakeRules.ReasonOfSoundEnd(problem);
        if (takeReason.Length > 0)
        {
            PianoRoll.PlaybackStopped(takeReason);
            ScorePlaybackStopped(takeReason);
        }

        // After a sleep of the PC the cursor stays where playing stopped, as with Pause.
        if (problem == PlaybackEngine.AsleepSentence)
        {
            PauseByPerson();
        }
        else
        {
            EndSound(backToStart: true);
        }

        Message = problem;
    }

    /// <summary>
    /// The window is minimised or the Editor's page is not shown: nothing it draws can be seen, so the ticks leave out the drawing (the sound goes on);
    /// when it shows again the music is drawn once at the place the sound has reached.
    /// </summary>
    public void SetWindowMinimised(bool isMinimised)
    {
        windowIsMinimised = isMinimised;
        KeepScreenOn();
        ShowAgainIfSeen();
    }

    /// <summary>The Editor's page was shown or hidden (another area opened).</summary>
    public void SetPageShown(bool isShown)
    {
        pageIsShown = isShown;
        KeepScreenOn();
        ShowAgainIfSeen();
    }

    private bool IsHiddenFromView => windowIsMinimised || !pageIsShown;

    private void ShowAgainIfSeen()
    {
        if (IsHiddenFromView || !hasSkippedTicks)
        {
            return;
        }

        hasSkippedTicks = false;
        OnPlayTick();
        Redraw();
    }

    /// <summary>Every tick: the cursor and play line move to the sounding beat; only the overlay is drawn again (the music only when it scrolls).</summary>
    private void OnPlayTick()
    {
        if (screen is null || transport is null || !transport.IsPlaying || !player.HasSound)
        {
            return;
        }

        if (IsHiddenFromView)
        {
            hasSkippedTicks = true;
            return;
        }

        BeatDot = transport.BeatDotAt(player.HeardMilliseconds);
        double milliseconds = player.Position.TotalMilliseconds;
        bool isChanged = transport.Tick(milliseconds);
        ShowCounter(transport.CounterAt(milliseconds, trainer is null || !player.HasStarted ? PlaySpeedPercent : player.SpeedPercent));
        ShowTrainerSpeed();
        // One value for both views, because in the split view the score turns the roll too.
        bool isHolding = PianoRoll.IsGestureActive || mouse?.IsPressed == true;
        if (ShowsRoll)
        {
            PianoRoll.ShowPlayLine(transport.WrittenTickAt(milliseconds), follows: transport.FollowsNow(isHolding));
        }

        // A hidden score does not turn its page: that waits until it shows again.
        if (!ShowsScore)
        {
            isScoreDue = true;
        }
        else if (transport.Follow(isHolding))
        {
            Redraw();
            return;
        }

        if (isChanged)
        {
            UpdateOverlay();
        }
    }

    private void PauseFollowing()
    {
        transport?.UserScrolled();
        OnPropertyChanged(nameof(ShowsFollowButton));
    }

    /// <summary>A note typed or changed is heard on its own (a second player, so it never stops the song).</summary>
    private void HearEntry(EditorAction action, BeatPosition? before)
    {
        PerfLog.PlayRequested("typed note");
        byte[]? bytes = transport?.EntrySound(action, before);
        if (bytes is null)
        {
            return;
        }

        entryPlayer.Play(SoundTimeline.From(bytes), TimeSpan.Zero, []);
    }

    /// <summary>A bend that was just applied to the note is heard once, with its bend (only when "hear entered notes" is on and the song is not playing).</summary>
    private void HearBend(BeatPosition? position)
    {
        byte[]? bytes = position is null ? null : transport?.BendSound(position);
        if (bytes is not null)
        {
            entryPlayer.Play(SoundTimeline.From(bytes), TimeSpan.Zero, []);
        }
    }

    /// <summary>A click on a drum pad is heard before the hit goes in (the pad's drum at the beat's velocity and the track's volume; silent on a muted track).</summary>
    private void HearPad(int sound)
    {
        byte[]? bytes = transport?.PadSound(sound);
        if (bytes is not null)
        {
            entryPlayer.Play(SoundTimeline.From(bytes), TimeSpan.Zero, []);
        }
    }

    private int ScreenLines() => Math.Max(1, (screen?.Placed.Count ?? 1) - 1);

    /// <summary>The window's score colours (set in AppLook.cs for the chosen theme and main colour).</summary>
    private static EditorColours CurrentColours() => new(ColourOf("ScoreNoteBrush"), ColourOf("ScoreStaffLineBrush"), ColourOf("ScoreSheetBrush"));

    private static SKColor ColourOf(string key)
    {
        var brush = (SolidColorBrush)Application.Current.Resources[key];
        Color color = brush.Color;
        return new SKColor(color.R, color.G, color.B, (byte)Math.Round(color.A * brush.Opacity));
    }
}
