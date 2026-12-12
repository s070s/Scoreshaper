using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using SkiaSharp;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The piano roll of the Editor: holds the roll's model and viewport for the active track (staff 0, voice 0), paints them into a
/// bitmap with <see cref="RollPainter"/>, and keeps them in step with the Editor (edits, undo, track and song changes, selection,
/// colours). Nothing here edits notes. EditorViewModel owns it and calls <see cref="Update"/> whenever the song may have changed.
/// </summary>
public sealed partial class PianoRollViewModel : ObservableObject, IDisposable
{
    private const int EditedVoice = 0;
    private const int StaffIndex = 0;
    private const double ZoomPerNotch = 1.15;
    private const double WheelRowsPerNotch = 3;
    private const double WheelDelta = 120;
    private const double MiddleZoomFactor = 1.25;
    private const int SaveAfterMilliseconds = 500;
    private const int LowestPitch = 0;
    private const string IdleHint = "Wheel: up and down. Shift+wheel: sideways. Ctrl+wheel: zoom time. Alt+wheel: zoom pitch. Middle button drag: move.";
    private const string NoTrackHint = "Add a track first";
    private const string NoDrumRow = "No drum";
    private const string EmptyTrackHint = "Click with the Pencil to add notes";

    private readonly IPianoRollHost host;
    private readonly Func<EditorSettings> editorSettings;
    private readonly Action saveSettings;
    private readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(SaveAfterMilliseconds) };
    private EditorScreen? screen;
    private RollModel? model;
    private int modelTrack = -1;
    private RollRulerMarks marks = RollRulerMarks.None;
    private RollColours colours = RollColours.Light;
    private HashSet<SelectedItem> paintedSelection = new HashSet<SelectedItem>();
    private WriteableBitmap? bitmap;
    private bool isShown;
    private bool isStale;
    private bool needsPaint;
    private bool needsCentering;
    private int changesSinceBuild;
    private IReadOnlyList<int>? changedBars;
    private bool isUpdatingScroll;
    private (double X, double Y)? panFrom;
    private bool isHovering;

    public PianoRollViewModel(IPianoRollHost host, Func<EditorSettings> editorSettings, Action saveSettings)
    {
        this.host = host;
        this.editorSettings = editorSettings;
        this.saveSettings = saveSettings;
        saveTimer.Tick += (_, _) => SaveZoom();
        autoScrollTimer.Tick += (_, _) => OnAutoScrollTick();
    }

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
        autoScrollTimer.Stop();
        FlushZoom();
    }

    /// <summary>A song was opened (or closed, with null): the roll is built again from scratch and opens at the cursor.</summary>
    public void SetSong(EditorScreen? newScreen)
    {
        FlushZoom();
        CancelGesture();
        gestures = null;
        laneGestures = null;
        lanePreview = [];
        dynamics = [];
        isScaleViewStale = true;
        rulerDrag.Cancel();
        TimeSelection = null;
        loopRange = null;
        playTick = null;
        screen = newScreen;
        editNotice = "";
        if (newScreen is not null)
        {
            newScreen.RollView = this;
        }

        ShareGridWithEditor();
        model = null;
        modelTrack = -1;
        marks = RollRulerMarks.None;
        paintedSelection = new HashSet<SelectedItem>();
        isStale = newScreen is not null;
        changesSinceBuild = 0;
        changedBars = null;
        needsCentering = true;
        needsPaint = true;
        var settings = editorSettings();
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
    }

    /// <summary>The history of the open song changed (an edit, undo, redo, a tool's trial): the notes must be read again.</summary>
    public void NoteHistoryChanged()
    {
        isStale = true;
        changesSinceBuild++;
    }

    /// <summary>The edit that has just changed the history changed these bars: when it is the only change, only they are read again.</summary>
    public void NoteEdited(IReadOnlyList<int> bars)
    {
        if (bars.Count > 0)
        {
            changedBars = bars;
        }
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
        View.Height = height;
        needsPaint = true;
        Update();
    }

    /// <summary>Brings the roll in step with the Editor: the track, the notes, the selection and the cursor line. Cheap when nothing changed.</summary>
    public void Update()
    {
        if (screen is null || !isShown)
        {
            return;
        }

        SyncModel();
        if (model is null)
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

        var selection = SelectedNotes();
        if (needsPaint || !paintedSelection.SetEquals(selection))
        {
            Paint(selection);
        }

        ShowCursorLine();
        ShowPlayMarks();
        ShowIdleStatus();
    }

    /// <summary>The wheel: up and down (pitch), with Shift sideways (time), with Ctrl zoom in time at the mouse, with Alt zoom in pitch (FR-A11 to A13).</summary>
    public void Wheel(int delta, double x, double y, bool shift, bool ctrl, bool alt)
    {
        double notches = delta / WheelDelta;
        double zoom = Math.Pow(ZoomPerNotch, notches);
        if (ctrl)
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

        if (ctrl || alt)
        {
            RememberZoom();
        }

        if (ctrl || shift)
        {
            host.RollScrolledByHand();
        }

        Repaint();
    }

    /// <summary>Ctrl+Plus and Ctrl+Minus: zoom in time around the middle of the grid (BR-GA42).</summary>
    public void ZoomTime(bool zoomsIn)
    {
        double middle = RollViewport.KeyColumnWidth + (View.GridWidth / 2);
        View.ZoomTimeAt(middle, zoomsIn ? MiddleZoomFactor : 1 / MiddleZoomFactor);
        host.RollScrolledByHand();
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
            host.RollScrolledByHand();
        }

        panFrom = (x, y);
        Repaint();
    }

    public void EndPan() => panFrom = null;

    public bool IsPanning => panFrom is not null;

    /// <summary>The mouse is at the point (DIPs): the status line says which pitch and bar.beat it is over.</summary>
    public void HoverAt(double x, double y)
    {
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
        string text = isRuler ? $"Bar.beat {place}" : $"{PitchName(hit.Pitch)}   bar.beat {place}";
        text = chord.Length == 0 ? text : $"{text}   {ChordNameStart}{chord}";
        StatusText = model.NoteCount == 0 ? $"{text}   {EmptyTrackHint}" : text;
    }

    public void HoverEnd()
    {
        isHovering = false;
        ShowIdleStatus();
    }

    partial void OnHorizontalValueChanged(double value)
    {
        if (isUpdatingScroll || model is null)
        {
            return;
        }

        View.ScrollTick = (long)Math.Round(value);
        host.RollScrolledByHand();
        Repaint();
    }

    partial void OnVerticalValueChanged(double value)
    {
        if (isUpdatingScroll || model is null)
        {
            return;
        }

        View.TopPitch = View.HighestValue - value;
        Repaint();
    }

    /// <summary>Reads the model again when the track changed or edits are waiting: only the changed bars when one edit is the only change.</summary>
    private void SyncModel()
    {
        int track = screen!.ActiveTrack;
        if (model is null || track != modelTrack)
        {
            BuildModel(track);
            needsCentering = true;
            return;
        }

        if (!isStale)
        {
            return;
        }

        bool isOneEdit = changesSinceBuild == 1 && changedBars is not null;
        if (isOneEdit)
        {
            model.RebuildBars(screen.Score, changedBars!);
        }
        else
        {
            BuildModel(track);
        }

        AfterRead();
    }

    private void BuildModel(int track)
    {
        var score = screen!.Score;
        model = track < score.Tracks.Count ? RollModel.Build(score, track, StaffIndex, EditedVoice) : null;
        modelTrack = track;
        AfterRead();
        OnPropertyChanged(nameof(PencilToolTip));
        NotifyTrackKindChanged();
    }

    private void AfterRead()
    {
        isStale = false;
        changesSinceBuild = 0;
        changedBars = null;
        needsPaint = true;
        tempoBar = -1;
        if (model is null)
        {
            View.DrumRows = null;
            return;
        }

        UpdateDrumRows();
        marks = RollRulerMarks.From(screen!.Score);
        dynamics = RollDynamicsMark.From(screen.Score, model);
        isScaleViewStale = true;
        View.SetSong(model.Time);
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
        var time = model!.Time;
        if (model.NoteCount == 0 || time.BarCount == 0)
        {
            View.FitTo([], time);
            return;
        }

        int bar = Math.Clamp(screen!.Cursor.Bar, 0, time.BarCount - 1);
        var nearbyNotes = model.NotesIn(time.BarStart(Math.Max(0, bar - 1)), time.BarEnd(Math.Min(time.BarCount - 1, bar + 1)), LowestPitch, RollViewport.MaxPitch)
            .Where(note => !note.IsFaint)
            .ToList();
        View.CenterOn(CursorTick(), CenterPitch(nearbyNotes));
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
            : ((model!.LowestPitch ?? screen!.Cursor.Pitch) + (model.HighestPitch ?? screen!.Cursor.Pitch)) / 2;
    }

    /// <summary>The written tick of the Editor's cursor: its bar's start plus the beat's place in the bar.</summary>
    private long CursorTick()
    {
        var time = model!.Time;
        int bar = Math.Clamp(screen!.Cursor.Bar, 0, time.BarCount - 1);
        double beatStart = screen.Cursor.CurrentBeat?.DisplayStart ?? 0;
        return time.BarStart(bar) + (long)Math.Round(beatStart);
    }

    /// <summary>The Editor's selection as the roll's notes: a selected whole beat stands for each note of that beat.</summary>
    private HashSet<SelectedItem> SelectedNotes()
    {
        var found = new HashSet<SelectedItem>();
        var time = model!.Time;
        foreach (var item in screen!.Selection.Items)
        {
            var position = item.Position;
            bool isInRoll = position.Track == modelTrack && position.Staff == StaffIndex && position.Bar >= 0 && position.Bar < time.BarCount;
            if (!isInRoll)
            {
                continue;
            }

            if (item.NoteKey is not null)
            {
                found.Add(item);
                continue;
            }

            foreach (var note in model.NotesInBar(position.Bar).Where(note => note.Position == position))
            {
                found.Add(note.Item);
            }
        }

        return found;
    }

    private void Paint(HashSet<SelectedItem> selection)
    {
        needsPaint = false;
        paintedSelection = selection;
        ApplyLaneHeight();
        var track = screen!.Score.Tracks[modelTrack];
        var input = new RollPaintInput(
            model!, View, colours, selection, GridStep.Ticks, marks, IsDrumTrack, TrackRanges.Of(track), dynamics, lanePreview.Count > 0 ? lanePreview : null, CurrentScaleView(), StringsOfTrack(modelTrack));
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
        if (model is null || screen is null || View.Width < 1 || View.Height < 1)
        {
            return;
        }

        Paint(SelectedNotes());
        ShowCursorLine();
        ShowPlayMarks();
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
        if (screen is null || model is null || isHovering)
        {
            return;
        }

        string hint = model.NoteCount == 0 ? EmptyTrackHint : IdleHint;
        string chord = ChordStatusText();
        string shown = chord.Length == 0 ? hint : $"{chord}   {hint}";
        StatusText = editNotice.Length == 0 ? shown : $"{editNotice}   {shown}";
    }

    /// <summary>The name of a row for the status line: a note name, or on a drum track the drum's name ("No drum" below the last row).</summary>
    private string PitchName(int pitch)
    {
        if (View.DrumRows is null)
        {
            return NoteNames.ToName(pitch);
        }

        return pitch < 0 ? NoDrumRow : RollDrumRows.NameOf(pitch);
    }

    /// <summary>The roll's own zoom is saved a moment after the last change, so a wheel burst writes the settings file once.</summary>
    private void RememberZoom()
    {
        saveTimer.Stop();
        saveTimer.Start();
    }

    private void SaveZoom()
    {
        saveTimer.Stop();
        var settings = editorSettings();
        settings.RollBeatWidth = View.BeatWidth;
        settings.RollRowHeight = View.RowHeight;
        saveSettings();
    }

    private void FlushZoom()
    {
        if (saveTimer.IsEnabled)
        {
            SaveZoom();
        }
    }
}
