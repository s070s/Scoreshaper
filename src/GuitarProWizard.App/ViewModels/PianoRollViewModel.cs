using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using SkiaSharp;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The piano roll of the Editor: holds the roll's model and viewport for the active track (the cursor's staff and voice), paints them into a
/// bitmap with <see cref="RollPainter"/>, and keeps them in step with the Editor (edits, undo, track and song changes, selection,
/// colours). Nothing here edits notes. EditorViewModel owns it and calls <see cref="Update"/> whenever the song may have changed.
/// </summary>
public sealed partial class PianoRollViewModel : ObservableObject, IDisposable
{
    private const int FirstVoice = 0;
    private const int FirstStaff = 0;
    private const double ZoomPerNotch = 1.15;
    private const double WheelRowsPerNotch = 3;
    private const double WheelDelta = 120;
    private const double MiddleZoomFactor = 1.25;
    private const int LowestPitch = 0;
    private const string IdleHint = "Wheel: up and down. Shift+wheel: sideways. Ctrl+wheel: zoom time. Alt+wheel: zoom the rows. Middle button drag: move.";
    private const string NoTrackHint = "Add a track first";
    private const string NoDrumRow = "No drum";
    private const string EmptyTrackHint = "Click with the Pencil to add notes";
    private const string FirstTimeTip = "Press F1 for the piano roll guide, and right-click a note for its tools.";

    private readonly IPianoRollHost host;
    private readonly Func<EditorSettings> editorSettings;
    private readonly Action saveSettings;
    private readonly Action saveQuickly;
    private EditorScreen? screen;
    private RollSync? sync;
    private int shownTrack = -1;
    private bool mustReadAll;
    private RollRulerMarks marks = RollRulerMarks.None;
    private RollColours colours = RollColours.Light;
    private HashSet<SelectedItem> paintedSelection = new HashSet<SelectedItem>();
    private int paintedOtherTracksVersion = -1;
    private WriteableBitmap? bitmap;
    private bool isShown;
    private bool needsPaint;
    private bool needsCentering;

    /// <summary>Set when the person chose another track inside the roll: the next read of it keeps the time and the zoom.</summary>
    private RollKeptView? keptView;
    private bool isUpdatingScroll;
    private (double X, double Y)? panFrom;
    private bool isHovering;

    public PianoRollViewModel(IPianoRollHost host, Func<EditorSettings> editorSettings, Action saveSettings, Action saveQuickly)
    {
        this.saveQuickly = saveQuickly;
        this.host = host;
        this.editorSettings = editorSettings;
        this.saveSettings = saveSettings;
        autoScrollTimer.Tick += (_, _) => OnAutoScrollTick();
        StartMidiInput();
        ShareBendLimitsWithTools();
        EditorKeys.KeysChanged += ShowChangedKeys;
    }

    /// <summary>The person's keys changed: the tool tooltips are read again.</summary>
    private void ShowChangedKeys(object? sender, EventArgs eventArgs)
    {
        string[] tips = [nameof(PencilToolTip), nameof(SelectToolTip), nameof(EraseToolTip), nameof(PointToolTip), nameof(StampToolTip), nameof(CutToolTip), nameof(BrushToolTip)];
        foreach (string tip in tips)
        {
            OnPropertyChanged(tip);
        }
    }

    /// <summary>True while the keyboard is in the roll (set by its view): F1 then opens the guide's Piano roll chapter (BR-GI14).</summary>
    public bool HasKeyboard { get; set; }

    /// <summary>What the roll shows of the song and how it is zoomed.</summary>
    public RollViewport View { get; } = new();

    /// <summary>The roll as a picture, in the size of <see cref="View"/>.</summary>
    [ObservableProperty]
    private ImageSource? picture;

    /// <summary>The thin line under the roll: the pitch and bar.beat under the mouse, else a hint.</summary>
    [ObservableProperty]
    private string statusText = "";

    /// <summary>The cursor line: where the Editor's cursor is in time, as a margin of a full-height line; hidden when it is out of view.</summary>
    [ObservableProperty]
    private Thickness cursorLineMargin;

    [ObservableProperty]
    private bool showsCursorLine;

    [ObservableProperty]
    private double horizontalMaximum;

    [ObservableProperty]
    private double horizontalValue;

    [ObservableProperty]
    private double horizontalPage = 1;

    [ObservableProperty]
    private double verticalMaximum;

    [ObservableProperty]
    private double verticalValue;

    [ObservableProperty]
    private double verticalPage = 1;

    public void Dispose()
    {
        EditorKeys.KeysChanged -= ShowChangedKeys;
        DropRecording();
        autoScrollTimer.Stop();
        StopMidiInput();
        DropPendingTaps();
        DropSync();
    }

    /// <summary>The notes of the roll's track as the song is now, read fresh from the keeper each time (a whole read makes a new model); null before the roll was shown or without a track.</summary>
    private RollModel? Model => sync?.Model;

    private int ModelTrack => Model?.TrackIndex ?? -1;

    /// <summary>The staff and the voice the roll edits: the keeper's choice, which follows the Editor's cursor.</summary>
    private int StaffIndex => sync?.StaffIndex ?? FirstStaff;

    private int EditedVoice => sync?.VoiceIndex ?? FirstVoice;

    /// <summary>A song was opened (or closed, with null): the roll gets a new keeper at its first paint, reads the song from scratch and opens at the cursor.</summary>
    public void SetSong(EditorScreen? newScreen)
    {
        DropRecording();
        DropPendingTaps();
        CancelGesture();
        gestures = null;
        laneGestures = null;
        lanePreview = [];
        dynamics = [];
        isScaleViewStale = true;
        rulerDrag.Cancel();
        TimeSelection = null;
        // "Show technique only" was chosen for the song before.
        View.HighlightMarks = RollMark.None;
        playTick = null;
        DropSync();
        ResetKeyboardInput();
        screen = newScreen;
        PublishLiveVoice();
        editNotice.Say("");
        if (newScreen is not null)
        {
            newScreen.RollView = this;
            StartScaleOfNewSong();
        }

        ShareGridWithEditor();
        shownTrack = -1;
        marks = RollRulerMarks.None;
        paintedSelection = new HashSet<SelectedItem>();
        needsCentering = true;
        needsPaint = true;
        var settings = editorSettings();
        // The times of the song before would limit the saved width; the first read brings those of this song.
        View.SetSong(RollTimeMap.From(new AlphaTab.Model.Score()));
        View.BeatWidth = settings.RollBeatWidth;
        View.RowHeight = settings.RollRowHeight;
        if (newScreen is null)
        {
            Picture = null;
            bitmap = null;
            ShowsCursorLine = false;
            StatusText = "";
            PlayMarks = RollPlayMarks.None;
        }
    }

    /// <summary>The roll came on screen or went off it. Its view (scroll and zoom) is kept for the open song (BR-GA25).</summary>
    public void Show(bool shown)
    {
        isShown = shown;
        needsPaint = true;
        Update();
        PublishLiveVoice();
    }

    /// <summary>The keeper of this song's roll (one per open song, made at the first paint): the Editor's changes run through it, so it knows what to read again.</summary>
    private RollSync EnsureSync()
    {
        if (sync is not null)
        {
            return sync;
        }

        sync = new RollSync(screen!, FirstStaff, FirstVoice) { FollowsActiveVoice = true, FollowsCursorStaff = true };
        screen!.RollSync = sync;
        screen.BarsChanged += OnBarsChanged;
        mustReadAll = true;
        return sync;
    }

    /// <summary>Lets go of the keeper of the song that is closing; the next song gets a new one.</summary>
    private void DropSync()
    {
        if (screen is not null)
        {
            screen.RollSync = null;
            screen.BarsChanged -= OnBarsChanged;
        }

        sync?.Dispose();
        sync = null;
    }

    /// <summary>Bars were inserted or deleted: the time selection and the loop stay on the same music (SS-PR-S1-22).</summary>
    private void OnBarsChanged(RollBarChange change)
    {
        TimeSelection = RollSync.KeepTimeRange(TimeSelection, change);
    }

    /// <summary>
    /// Chooses the edited voice of a roll that does not follow the Editor's. This roll follows the Editor's active voice, which overrules the choice, so
    /// nothing calls this.
    /// </summary>
    public void SetVoice(int voice)
    {
        if (screen is null)
        {
            return;
        }

        EnsureSync().SetVoice(voice);
        Update();
    }

    /// <summary>The score colours changed (theme, main colour): the roll is painted again in them (BR-GF43).</summary>
    public void ColoursChanged()
    {
        colours = PianoRollColours.Current();
        needsPaint = true;
        Update();
    }

    /// <summary>The size of the picture area in DIPs and its display scale; the picture is made at <paramref name="scale"/> times that.</summary>
    public void SetSize(double width, double height, double scale)
    {
        if (width < 1 || height < 1 || (View.Width == width && View.Height == height && View.Scale == scale))
        {
            return;
        }

        View.Scale = scale;
        View.Width = width;
        KeepingMiddleRow(() => View.Height = height);
        needsPaint = true;
        Update();
    }

    /// <summary>
    /// Runs a change of the grid's height and keeps the row in its middle where it was, so the notes the roll centred on stay in view when the window
    /// or the lane grows or shrinks (the top row alone would push them out at the bottom).
    /// </summary>
    private void KeepingMiddleRow(Action changeHeight)
    {
        double oldGridHeight = View.GridHeight;
        double middle = View.TopPitch - (oldGridHeight / 2 / View.RowHeight);
        changeHeight();
        if (oldGridHeight > 0 && View.GridHeight != oldGridHeight)
        {
            View.TopPitch = middle + (View.GridHeight / 2 / View.RowHeight);
        }
    }

    /// <summary>Brings the roll in step with the Editor: the track, the notes, the selection and the cursor line. Cheap when nothing changed.</summary>
    public void Update()
    {
        if (screen is null || !isShown)
        {
            return;
        }

        // The first update of a song makes the keeper and reads the whole track: that is the roll opening (BR-GF25).
        if (sync is null)
        {
            PerfLog.Time(PerfLog.RollKind, "Roll open (read and paint)", UpdateNow);
            return;
        }

        UpdateNow();
    }

    private void UpdateNow()
    {
        ReadModel();
        if (Model is null)
        {
            ShowNoModel();
            return;
        }

        if (View.Width < 1 || View.Height < 1)
        {
            return;
        }

        ApplyLaneHeight();
        if (needsCentering)
        {
            CenterOnCursor();
        }

        ChooseRowsOfKeptView();

        var selection = SelectedNotes();
        bool haveOtherTracksChanged = sync!.OtherTracks.Version != paintedOtherTracksVersion;
        if (needsPaint || haveOtherTracksChanged || HasOriginalChanged() || !paintedSelection.SetEquals(selection))
        {
            Paint(selection);
        }

        ReadSyncMarks();
        ShowCursorLine();
        ShowPlayMarks();
        ShowIdleStatus();
        TellFirstTime();
    }

    /// <summary>The one-time tip of BR-GI13: the first time the roll is on screen, its status line says what it is for; the settings remember that it was said.</summary>
    private void TellFirstTime()
    {
        var settings = editorSettings();
        if (settings.RollTipShown)
        {
            return;
        }

        settings.RollTipShown = true;
        saveSettings();
        editNotice.Say(FirstTimeTip);
        ShowIdleStatus();
    }

    /// <summary>The wheel: up and down (pitch), with Shift sideways (time), with Ctrl zoom in time at the mouse, with Alt zoom in pitch (FR-A11 to A13).</summary>
    public void Wheel(int delta, double x, double y, bool shift, bool ctrl, bool alt)
    {
        if (ChangeStampByWheel(delta, x, y, shift, ctrl, alt))
        {
            return;
        }

        double notches = delta / WheelDelta;
        double zoom = Math.Pow(ZoomPerNotch, notches);
        bool zoomsTime = RollHitTest.ZoomsTimeByWheel(View, x, y, shift, ctrl, alt);
        if (zoomsTime)
        {
            View.ZoomTimeAt(x, zoom);
        }
        else if (alt)
        {
            View.ZoomPitchAt(y, zoom);
        }
        else if (shift)
        {
            View.ScrollBy(-notches * View.BeatWidth, 0);
        }
        else
        {
            View.ScrollBy(0, -notches * WheelRowsPerNotch * View.RowHeight);
        }

        if (zoomsTime || alt)
        {
            RememberZoom();
        }

        if (zoomsTime || shift)
        {
            ScrolledByHand();
        }

        MoveHeldDrag();
        Repaint();
    }

    /// <summary>A sideways touchpad swipe (FR-A16): scrolls in time only. It never reaches the Stamp's wheel, which changes the chord inversion with Shift. A positive delta means right.</summary>
    public void ScrollSideways(int delta)
    {
        View.ScrollBy(delta / WheelDelta * View.BeatWidth, 0);
        ScrolledByHand();
        MoveHeldDrag();
        Repaint();
    }

    /// <summary>Ctrl+Plus and Ctrl+Minus: zoom in time around the middle of the grid (BR-GA42).</summary>
    public void ZoomTime(bool zoomsIn)
    {
        double middle = RollViewport.KeyColumnWidth + (View.GridWidth / 2);
        View.ZoomTimeAt(middle, zoomsIn ? MiddleZoomFactor : 1 / MiddleZoomFactor);
        ScrolledByHand();
        RememberZoom();
        Repaint();
    }

    /// <summary>The middle button went down: dragging moves the view (FR-A14).</summary>
    public void BeginPan(double x, double y) => panFrom = (x, y);

    public void PanTo(double x, double y)
    {
        if (panFrom is not { } from)
        {
            return;
        }

        View.ScrollBy(from.X - x, from.Y - y);
        if (from.X != x)
        {
            ScrolledByHand();
        }

        panFrom = (x, y);
        Repaint();
    }

    public void EndPan() => panFrom = null;

    public bool IsPanning => panFrom is not null;

    /// <summary>The mouse is at the point (DIPs): the status line says which pitch and bar.beat it is over.</summary>
    public void HoverAt(double x, double y)
    {
        var model = Model;
        if (model is null)
        {
            return;
        }

        isHovering = true;
        var hit = RollHitTest.At(model, View, x, y);
        if (hit.Kind == RollHitKind.Outside)
        {
            HoverEnd();
            return;
        }

        string place = model.Time.BarBeatText(hit.Tick);
        bool isRuler = hit.Kind == RollHitKind.Ruler;
        string chord = isRuler ? "" : RollChordNames.NameAt(model, hit.Tick, KeySignatureAt(hit.Tick));
        string text = isRuler ? $"Bar.beat {place}" : $"{PitchName(hit.Pitch, hit.Tick)}   bar.beat {place}";
        text = hit.Note is { } note ? $"{text}   {RollStatusWords.NoteFacts(note, StringsOfTrack(ModelTrack))}" : text;
        text = chord.Length == 0 ? text : $"{text}   {ChordNameStart}{chord}";
        string names = isRuler ? marks.NamesAt(model.Time, hit.Tick) : "";
        text = names.Length == 0 ? text : $"{text}   {names}";
        string outside = hit.Note is { } red ? RollStatusWords.OutsideOf(red, TrackRanges.Of(screen!.Score.Tracks[ModelTrack])) : "";
        text = outside.Length == 0 ? text : $"{text}   {outside}";
        // Over a note the Cut tool cannot cut, the line says why.
        string cutHint = Tool == RollTool.Cut ? ReadyGestures().CutHintAt(x, y) : "";
        text = cutHint.Length > 0 ? cutHint : text;
        bool isDoubled = !isRuler && View.DrumRows is null && RollOverlaps.IsAt(model, hit.Tick, hit.Pitch);
        text = isDoubled ? $"{text}   {RollOverlaps.Sentence}" : text;
        StatusText = model.NoteCount == 0 ? $"{text}   {EmptyTrackHint}" : text;
    }

    public void HoverEnd()
    {
        isHovering = false;
        ShowIdleStatus();
    }

    partial void OnHorizontalValueChanged(double value)
    {
        if (isUpdatingScroll || Model is null)
        {
            return;
        }

        View.ScrollTick = (long)Math.Round(value);
        ScrolledByHand();
        Repaint();
    }

    partial void OnVerticalValueChanged(double value)
    {
        if (isUpdatingScroll || Model is null)
        {
            return;
        }

        View.TopPitch = View.HighestValue - value;
        Repaint();
    }

    /// <summary>
    /// Asks the keeper whether the song changed since the last paint (the track, an edit, undo, bars that moved): it reads only the changed bars when one edit
    /// is the only change, else the whole track. When the notes changed the roll paints again, with the ruler's marks and the dynamics worked out anew.
    /// </summary>
    private void ReadModel()
    {
        var refresh = EnsureSync().Refresh();
        int track = ModelTrack;
        bool isOtherTrack = track != shownTrack;
        bool isWholeRead = mustReadAll || isOtherTrack || refresh.Kind == RollRefreshKind.Whole;
        mustReadAll = false;
        if (isOtherTrack)
        {
            shownTrack = track;
            needsCentering = keptView is null;
        }

        if (isWholeRead || refresh.NeedsPaint)
        {
            AfterRead();
        }

        // The notes a drag holds are named by their old places, so a change of the song ends the drag.
        if (refresh.NeedsPaint && IsGestureActive)
        {
            CancelGesture();
        }

        if (isWholeRead)
        {
            OnPropertyChanged(nameof(PencilToolTip));
            NotifyTrackKindChanged();
            PublishLiveVoice();
        }
    }

    private void AfterRead()
    {
        needsPaint = true;
        tempoPlace = null;
        var model = Model;
        if (model is null)
        {
            View.DrumRows = null;
            return;
        }

        screen!.RollLoudness.Show(ModelTrack, model.EditedVoice);
        UpdateDrumRows();
        GuessKeyOfNewSong();
        marks = RollRulerMarks.From(screen!.Score);
        dynamics = RollDynamicsMark.From(screen.Score, model);
        ReadDynamicsBeats();
        isScaleViewStale = true;
        View.SetSong(model.Time);
        AfterScaleOrSongRead();
    }

    private void ShowNoModel()
    {
        Picture = null;
        bitmap = null;
        ShowsCursorLine = false;
        PlayMarks = RollPlayMarks.None;
        StatusText = NoTrackHint;
    }

    /// <summary>Opens the roll at the cursor: its bar and the notes around it are in the middle; a track without notes shows its first bars (FR-A22).</summary>
    private void CenterOnCursor()
    {
        needsCentering = false;
        needsPaint = true;
        var time = Model!.Time;
        if (time.BarCount == 0 || (Model.NoteCount == 0 && RollTrackSwitch.ShowsTheStartOfTheSong(screen!.Score, screen.Cursor.Bar)))
        {
            View.FitTo([], time);
            return;
        }

        // A track without notes in a song that has some, or far from the start: the cursor's place, at the zoom that is there.
        if (Model.NoteCount == 0)
        {
            View.CenterOn(CursorTick(), EmptyTrackPitch());
            return;
        }

        int bar = Math.Clamp(screen!.Cursor.Bar, 0, time.BarCount - 1);
        var nearbyNotes = Model.NotesIn(time.BarStart(Math.Max(0, bar - 1)), time.BarEnd(Math.Min(time.BarCount - 1, bar + 1)), LowestPitch, RollViewport.MaxPitch)
            .Where(note => !note.IsFaint)
            .ToList();
        View.CenterOn(CursorTick(), CenterPitch(nearbyNotes));
    }

    private int EmptyTrackPitch() => RollTrackSwitch.EmptyTrackPitch(screen!.Score.Tracks[ModelTrack].Staves[StaffIndex], View);

    /// <summary>After a track was chosen in the roll: from one track with keys to another a clicked note stays where it is, else only the rows are chosen.</summary>
    private void ChooseRowsOfKeptView()
    {
        if (keptView is not { } kept || shownTrack == kept.LeftTrack)
        {
            return;
        }

        keptView = null;
        if (kept.ClickedPitch is not null && !kept.LeftDrumTrack && !IsDrumTrack)
        {
            return;
        }

        var onScreen = Model!.NotesIn(View.ScrollTick, View.TickAt(View.Width), LowestPitch, RollViewport.MaxPitch).Where(note => !note.IsFaint).ToList();
        var all = Model.NotesIn(0, Model.Time.SongEnd + 1, LowestPitch, RollViewport.MaxPitch).Where(note => !note.IsFaint).ToList();
        View.CenterRow(RollTrackSwitch.RowPitch(View, kept.ClickedPitch, onScreen, all) ?? EmptyTrackPitch());
        needsPaint = true;
    }

    /// <summary>The pitch whose row goes in the middle: between the notes around the cursor, else between the track's notes; on a drum track the drum of the middle row.</summary>
    private int CenterPitch(List<RollNote> nearbyNotes)
    {
        if (View.DrumRows is { } rows)
        {
            var slots = nearbyNotes.Select(note => rows.SlotOf(note.Pitch)).OfType<int>().ToList();
            int middleSlot = slots.Count > 0 ? (slots.Min() + slots.Max()) / 2 : View.HighestValue / 2;
            return rows.SoundAtSlot(middleSlot) ?? LowestPitch;
        }

        return nearbyNotes.Count > 0
            ? (nearbyNotes.Min(note => note.Pitch) + nearbyNotes.Max(note => note.Pitch)) / 2
            : ((Model!.LowestPitch ?? screen!.Cursor.Pitch) + (Model.HighestPitch ?? screen!.Cursor.Pitch)) / 2;
    }

    /// <summary>The written tick of the Editor's cursor: its bar's start plus the beat's place in the bar.</summary>
    private long CursorTick() => sync?.CursorTick() ?? 0;

    /// <summary>The Editor's selection as the roll's notes (a whole beat stands for each of its notes, a tie chain for its first note); the keeper maps it.</summary>
    private HashSet<SelectedItem> SelectedNotes() => sync is null ? [] : [.. sync.OwnRollItems()];

    private void Paint(HashSet<SelectedItem> selection)
    {
        needsPaint = false;
        paintedSelection = selection;
        ApplyLaneHeight();
        var track = screen!.Score.Tracks[ModelTrack];
        var otherTracks = sync!.OtherTracks;
        paintedOtherTracksVersion = otherTracks.Version;
        var input = new RollPaintInput(
            Model!, View, colours, selection, GridStep.ExactTicks, marks, IsDrumTrack, TrackRanges.Of(track), dynamics, lanePreview.Count > 0 ? lanePreview : null, CurrentScaleView(), StringsOfTrack(ModelTrack),
            otherTracks, TimeSelection, editorSettings().RollShowDegrees, PitchLabelShift(), RollHands.IsKeyboard(track), PedalSpans())
        {
            Tool = Tool,
            ColourMode = NoteColourMode,
            ColourVoices = editorSettings().ColourVoices,
            TrackColour = TrackColours.Of(track) is { } trackColour ? RollTrackColours.Of(trackColour, colours) : null,
            ChosenColours = RollTrackColours.ChosenIn(screen.Score),
            LaneKind = LaneKind,
            DynamicsBeats = dynamicsBeats,
            Original = OriginalToShow(),
            WrongBars = RollPaintInput.WrongBarsOf(screen.BarLengthMarks, ModelTrack, Model!.StaffIndex),
        };
        RefreshTrackItems();
        using SKBitmap frame = RollPainter.Render(input);
        double dpi = 96 * View.Scale;
        if (bitmap is null || bitmap.PixelWidth != frame.Width || bitmap.PixelHeight != frame.Height || Math.Abs(bitmap.DpiX - dpi) > 0.5)
        {
            bitmap = new WriteableBitmap(frame.Width, frame.Height, dpi, dpi, PixelFormats.Pbgra32, null);
            Picture = bitmap;
        }

        bitmap.WritePixels(new Int32Rect(0, 0, frame.Width, frame.Height), frame.GetPixels(), frame.RowBytes * frame.Height, frame.RowBytes);
        ShowScrollBars();
    }

    /// <summary>The view changed (scroll, zoom): paints again and moves the cursor line and the scroll bars.</summary>
    private void Repaint()
    {
        if (Model is null || screen is null || View.Width < 1 || View.Height < 1)
        {
            return;
        }

        PerfLog.Time(PerfLog.RollKind, "Roll scroll or zoom paint", () =>
        {
            Paint(SelectedNotes());
            ShowCursorLine();
            ShowPlayMarks();
        });
    }

    /// <summary>The bar at the left edge of the grid (0 without a roll).</summary>
    private int FirstVisibleBar() => Model is { Time.BarCount: > 0 } model ? model.Time.BarAt(View.ScrollTick) : 0;

    /// <summary>The user scrolled sideways by hand: the Editor stops following the play line, and in the split view the score scrolls to the same bar (FR-T02).</summary>
    private void ScrolledByHand() => host.RollScrolledByHand(FirstVisibleBar());

    /// <summary>The roll scrolls so this bar is at its left edge (the song strip, Go to bar and the score's scroll in the split view: FR-T02, T13, T14).</summary>
    public void ScrollToBar(int bar)
    {
        if (!isShown || Model is null || View.Width < 1 || View.Height < 1)
        {
            return;
        }

        View.ScrollTick = sync!.TickOfBar(bar);
        Repaint();
    }

    private void ShowCursorLine()
    {
        double x = View.XOf(CursorTick());
        bool isInGrid = x >= RollViewport.KeyColumnWidth && x <= View.Width;
        ShowsCursorLine = isInGrid;
        double bottom = View.Height - RollViewport.RulerHeight - View.GridHeight;
        CursorLineMargin = new Thickness(x, RollViewport.RulerHeight, 0, bottom);
    }

    /// <summary>The scroll bars cover the song's length sideways and the pitches 127 down to 0 (on a drum track the drum rows) up and down; the viewport limits say how far.</summary>
    private void ShowScrollBars()
    {
        isUpdatingScroll = true;
        HorizontalPage = Math.Max(1, View.VisibleTicks.To - View.VisibleTicks.From);
        HorizontalMaximum = LatestScrollTick();
        HorizontalValue = View.ScrollTick;
        double visibleRows = View.GridHeight / View.RowHeight;
        VerticalPage = Math.Max(1, visibleRows);
        VerticalMaximum = Math.Max(0, View.HighestValue + 1 - visibleRows);
        VerticalValue = View.HighestValue - View.TopPitch;
        isUpdatingScroll = false;
    }

    /// <summary>The furthest the roll scrolls sideways: asks the viewport to clamp an absurd tick, then puts the real one back.</summary>
    private long LatestScrollTick()
    {
        long current = View.ScrollTick;
        View.ScrollTick = long.MaxValue;
        long latest = View.ScrollTick;
        View.ScrollTick = current;
        return latest;
    }

    private void ShowIdleStatus()
    {
        if (screen is null || Model is null)
        {
            return;
        }

        // Also while the mouse is over the roll: keys change the state there too.
        string notice = NoticeToShow();
        if (isHovering)
        {
            return;
        }

        if (recording.IsRecording)
        {
            StatusText = RecordingStatus;
            return;
        }

        // A notice is shown alone: next to the long wheel hint the status line is too short and cuts the hint off.
        if (notice.Length > 0)
        {
            StatusText = notice;
            return;
        }

        string hint = Model.NoteCount == 0 ? EmptyTrackHint : IdleHint;
        var chosen = SelectedNotes();
        string outside = RollStatusWords.OutsideAmong(Model, chosen, TrackRanges.Of(screen.Score.Tracks[ModelTrack]));
        StatusText = RollStatusWords.Idle(ChordStatusText(), chosen.Count, hint, outside);
    }

    /// <summary>The sentence that still holds in the state the roll is in now; "" when none does.</summary>
    private string NoticeToShow()
    {
        if (!editNotice.HasSentence)
        {
            return "";
        }

        var now = new RollNoticeState(ModelTrack, screen!.Cursor.Place, SelectedNotes(), $"{ScaleChoice} {ScaleRoot}", screen.History.SongRevision);
        return editNotice.SentenceIn(now, isPlaying: playTick is not null);
    }

    /// <summary>The name of a row for the status line: a note name, or on a drum track the drum's name ("No drum" below the last row).</summary>
    private string PitchName(int pitch, long tick)
    {
        if (pitch < 0)
        {
            return NoDrumRow;
        }

        return View.DrumRows is null ? Model!.PitchName(pitch + PitchLabelShift(), tick) : View.DrumRows.RowOf(pitch)?.Name ?? RollDrumRows.NameOf(pitch);
    }

    /// <summary>The roll's own zoom is kept at once; the quick save writes the settings file once for a wheel burst.</summary>
    private void RememberZoom()
    {
        var settings = editorSettings();
        settings.RollBeatWidth = View.BeatWidth;
        settings.RollRowHeight = View.RowHeight;
        saveQuickly();
    }
}
