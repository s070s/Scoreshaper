using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// Playing in the roll (FR-M03, FR-C24, FR-A23, FR-M18, FR-M22): the play line (or the whole sounding bar) and the lit notes on the overlay, the view
/// that follows the line page by page, the time selection and the loop flags, the start marker, and the tempo text. The sound, the cursor and the
/// loop switch stay the Editor's own (its transport); the roll only shows them. Nothing here paints the notes again unless the view scrolls.
/// </summary>
public sealed partial class PianoRollViewModel
{
    private const double PlayLineWidth = 2;

    // The tapped tempo is set a moment after the last tap (RollTapTempo.SettleAfterMilliseconds), so a run of taps makes one undo step (FR-M23).
    private readonly RollTapTempo tapTempo = new();
    private DispatcherTimer? tapSettleTimer;
    private double tappedTempo;

    private long? playTick;
    private bool isSettingLoop;
    private (long Quarter, int MarksPassed)? tempoPlace;
    private IReadOnlySet<int> selectedBars = new HashSet<int>();
    private IReadOnlyList<SelectedItem> unsureNotes = [];

    /// <summary>The play line, the lit notes, the time selection, the loop flags and the start marker, over the picture.</summary>
    [ObservableProperty]
    private RollPlayMarks playMarks = RollPlayMarks.None;

    /// <summary>The tempo at the play line, or at the cursor while nothing plays (FR-M22).</summary>
    [ObservableProperty]
    private string tempoText = "";

    /// <summary>The stretch of time chosen by dragging on the ruler (FR-D07); null when there is none. Ctrl+Space plays it and F9 loops it.</summary>
    public RollTimeRange? TimeSelection { get; private set; }

    /// <summary>
    /// The loop the Editor plays while looping is on: the flags' range, or the whole song when looping is on and no flags were set. Null without a loop
    /// (looping off and no flags), so the Editor's own loop (the selection, else the song) stays in charge.
    /// </summary>
    public RollTimeRange? EffectiveLoop()
    {
        if (Model is null)
        {
            return null;
        }

        return RollLoopRules.KeptInside(screen?.Loop, Model.Time) ?? (host.IsLooping ? RollLoopRules.WholeSong(Model.Time) : null);
    }

    /// <summary>The Editor's loop is being switched on (F9, the menu): the time selection becomes the loop, else the flags stay, else the whole song (FR-M26).</summary>
    public void PrepareLoop()
    {
        if (Model is null || isSettingLoop)
        {
            return;
        }

        screen!.SetLoop(RollLoopRules.WhenSwitchedOn(TimeSelection, EffectiveLoop(), Model.Time, RollLoopRules.IsEmptySong(screen!.Score)));
        ShowPlayMarks();
    }

    /// <summary>Playing moved to the written tick (null: nothing plays, or the count-in): the line, the lit notes and the tempo move; the view follows when asked.</summary>
    public void ShowPlayLine(long? tick, bool follows)
    {
        playTick = tick;
        if (!isShown || Model is null || screen is null)
        {
            return;
        }

        if (tick is { } at && follows && RollFollow.FollowPlayLine(View, at))
        {
            Repaint();
            return;
        }

        ShowPlayMarks();
    }

    /// <summary>Works the overlay out again from the play position, the cursor, the time selection and the loop.</summary>
    private void ShowPlayMarks()
    {
        if (Model is null || screen is null || View.Width < 1 || View.Height < 1 || Model.Time.BarCount == 0)
        {
            PlayMarks = RollPlayMarks.None;
            return;
        }

        var grid = new Rect(RollViewport.KeyColumnWidth, RollViewport.RulerHeight, View.GridWidth, View.GridHeight);
        var column = new Rect(RollViewport.KeyColumnWidth, 0, View.GridWidth, View.LaneTop);
        Rect? line = null;
        Rect? band = null;
        IReadOnlyList<Rect> lit = [];
        if (playTick is { } tick)
        {
            (line, band, lit) = PlayLineMarks(tick, grid);
        }

        double? startX = playTick is null ? StartMarkerX() : null;
        PlayMarks = new RollPlayMarks(
            line, band, lit, CutTo(TimeBandArea(column.Height), column), LoopFlagsNow(), startX, SelectedBarAreas(grid), UnsureNoteAreas(grid), RecordedNoteAreas(grid));
        ShowTempo();
        ShowIdleStatus();
    }

    /// <summary>The bars of the score's bar selection that are in view, as bands over the whole grid (FR-T05).</summary>
    private List<Rect> SelectedBarAreas(Rect grid)
    {
        var time = Model!.Time;
        if (selectedBars.Count == 0)
        {
            return [];
        }

        var (firstTick, lastTick) = View.VisibleTicks;
        var areas = new List<Rect>();
        for (int bar = time.BarAt(firstTick); bar < time.BarCount && time.BarStart(bar) <= lastTick; bar++)
        {
            var band = new Rect(View.XOf(time.BarStart(bar)), grid.Top, (time.BarEnd(bar) - time.BarStart(bar)) * View.PixelsPerTick, grid.Height);
            if (selectedBars.Contains(bar) && CutTo(band, grid) is { } shown)
            {
                areas.Add(shown);
            }
        }

        return areas;
    }

    /// <summary>The notes the Audio add-on was unsure about that are in view, as rectangles over their notes (FR-L09).</summary>
    private List<Rect> UnsureNoteAreas(Rect grid)
    {
        var areas = new List<Rect>();
        var model = Model;
        foreach (var item in unsureNotes)
        {
            if (model!.Find(item) is not { } note)
            {
                continue;
            }

            var area = View.DrumRows is null ? AreaOf(note.Start, note.SoundTicks, note.Pitch) : AreaOfHit(note.Start, note.Pitch);
            if (CutTo(area, grid) is { } shown)
            {
                areas.Add(shown);
            }
        }

        return areas;
    }

    /// <summary>Asks the keeper again which bars the score shows selected and which notes are unsure; done when the song or the selection changed, not at every scroll or play tick.</summary>
    private void ReadSyncMarks()
    {
        selectedBars = screen!.Selection.Items.Count == 0 ? new HashSet<int>() : sync!.SelectedBars();
        unsureNotes = sync!.UnsureItems();
    }

    private (Rect? Line, Rect? Band, IReadOnlyList<Rect> Lit) PlayLineMarks(long tick, Rect grid)
    {
        double x = View.XOf(tick);
        Rect? line = CutTo(new Rect(x - (PlayLineWidth / 2), grid.Top, PlayLineWidth, grid.Height), grid);
        Rect? band = null;
        if (host.PlayLineIsBar && RollPlayLine.BarBand(Model!.Time, tick) is { } bar)
        {
            band = CutTo(new Rect(View.XOf(bar.Start), grid.Top, (bar.End - bar.Start) * View.PixelsPerTick, grid.Height), grid);
        }

        var lit = RollPlayLine.LitNotes(Model!, tick)
            .Select(note => CutTo(View.DrumRows is null ? AreaOf(note.Start, note.SoundTicks, note.Pitch) : AreaOfHit(note.Start, note.Pitch), grid))
            .OfType<Rect>()
            .ToList();
        return (line, band, lit);
    }

    /// <summary>The time selection, or the one being dragged, from the top of the ruler down.</summary>
    private Rect TimeBandArea(double height)
    {
        var range = rulerDrag.IsActive && !rulerDrag.IsLoopDrag ? rulerDrag.Preview : TimeSelection;
        if (range is null)
        {
            return Rect.Empty;
        }

        return new Rect(View.XOf(range.Start), 0, (range.End - range.Start) * View.PixelsPerTick, height);
    }

    private RollLoopFlags? LoopFlagsNow()
    {
        var range = rulerDrag.IsActive && rulerDrag.IsLoopDrag && rulerDrag.Preview is { } preview ? preview : EffectiveLoop();
        return range is null ? null : new RollLoopFlags(View.XOf(range.Start), View.XOf(range.End), host.IsLooping);
    }

    /// <summary>The x of the place where playing would start (the Editor's cursor); null when it is outside the grid.</summary>
    private double? StartMarkerX()
    {
        double x = View.XOf(CursorTick());
        return x >= RollViewport.KeyColumnWidth && x <= View.Width ? x : null;
    }

    private void ShowTempo()
    {
        long tick = playTick ?? CursorTick();
        var place = RollPlayLine.TempoPlace(marks, tick);
        if (place == tempoPlace)
        {
            return;
        }

        tempoPlace = place;
        TempoText = RollPlayLine.TempoText(screen!.Score, tick);
    }

    /// <summary>The rectangle of something that lasts <paramref name="ticks"/> from <paramref name="start"/> on the row of the pitch.</summary>
    private Rect AreaOf(long start, int ticks, int pitch)
    {
        double width = Math.Max(SmallestMarkWidth, ticks * View.PixelsPerTick);
        double height = Math.Max(1, View.RowHeight - (2 * NoteRowInset));
        return new Rect(View.XOf(start), View.YOf(pitch) + NoteRowInset, width, height);
    }

    /// <summary>The mark of a drum hit: as wide as a row is tall, centred on its start (FR-R04, the same place as <see cref="RollHitTest.DrawnLeft"/>), on the row of the drum.</summary>
    private Rect AreaOfHit(long start, int sound)
    {
        double width = RollHitTest.DrumHitWidth(View);
        double height = Math.Max(1, View.RowHeight - (2 * NoteRowInset));
        return new Rect(View.XOf(start) - (width / 2), View.YOf(sound) + NoteRowInset, width, height);
    }

    /// <summary>The part of the area inside the limit; null when nothing of it is inside.</summary>
    private static Rect? CutTo(Rect area, Rect limit)
    {
        area.Intersect(limit);
        return area.IsEmpty ? null : area;
    }

    void IRollViewHost.RestoreTimeSelection(RollTimeRange? range) => SetTimeSelection(range);

    /// <summary>The time selection is this range (or none); the roll paints again because its arrows and x are part of the picture.</summary>
    private void SetTimeSelection(RollTimeRange? range)
    {
        TimeSelection = range;
        Repaint();
    }

    /// <summary>The loop is these ticks from now on, and looping is on (the ruler menu).</summary>
    private void SetLoop(RollTimeRange? range)
    {
        if (range is null)
        {
            return;
        }

        // The loop is the Editor's one (the score shows it as a band): setting it restarts the sound when it loops.
        screen!.SetLoop(range);
        isSettingLoop = true;
        host.SetLooping(true);
        isSettingLoop = false;
        ShowPlayMarks();
    }

    private void ClearLoop()
    {
        screen!.SetLoop(null);
        host.SetLooping(false);
        ShowPlayMarks();
    }

    /// <summary>The loop changed somewhere else (the Play menu, the score's band): the flags are drawn again.</summary>
    public void ShowLoopChange() => ShowPlayMarks();

    /// <summary>The roll's "Play" submenu: the Editor's own play actions with their keys (FR-A23, FR-M05, FR-M10, FR-M11, FR-M13).</summary>
    private RollMenuLine PlayMenuLine()
    {
        var lines = new List<RollMenuLine>();
        if (TimeSelection is not null)
        {
            lines.Add(EditorActionLine("Play the time selection", EditorAction.PlaySelection));
        }

        lines.Add(EditorActionLine(EditorMenuBar.FollowLine, EditorAction.Follow));
        lines.Add(EditorActionLine("Loop", EditorAction.ToggleLoop, isOption: true));
        lines.Add(EditorActionLine("Metronome", EditorAction.ToggleMetronome, isOption: true));
        lines.Add(EditorActionLine("Count-in", EditorAction.ToggleCountIn, isOption: true));
        lines.Add(ToolLine("Metronome volume…", EditorAction.MetronomeVolume));
        lines.Add(ToolLine("Play from bar…", EditorAction.PlayFromBar));
        lines.Add(ToolLine("Tap tempo", EditorAction.TapTempo));
        lines.Add(EditorActionLine("Slower", EditorAction.SlowerPlay));
        lines.Add(EditorActionLine("Faster", EditorAction.FasterPlay));
        return new RollMenuLine("Play", Children: lines);
    }

    private RollMenuLine EditorActionLine(string label, EditorAction action, bool isOption = false) =>
        new(label, EditorKeys.ShortcutOf(action), IsChecked: isOption && host.IsPlayOptionOn(action), Run: () => host.RunEditorAction(action));

    private RollMenuLine ToolLine(string label, EditorAction action) => new(label, Run: () => host.RunTool(action));

    // ----- Play from bar, metronome volume and tap tempo (IRollViewHost) -----

    EditResult IRollViewHost.PlayFromBar(int bar)
    {
        host.PlayFromBar(bar);
        return EditResult.Done([]);
    }

    int? IRollViewHost.MetronomeVolumePercent => host.MetronomeVolumePercent;

    EditResult IRollViewHost.SetMetronomeVolume(int percent)
    {
        host.MetronomeVolumePercent = percent;
        return EditResult.Done([]);
    }

    /// <summary>A tap: the tempo shows at once, and is set on the bar of the first tap when the tapping has stopped for a moment.</summary>
    EditResult IRollViewHost.TapTempo()
    {
        if (RollRefusal() is { Length: > 0 } refusal)
        {
            return EditResult.Refused(refusal);
        }

        int bar = Model!.Time.BarAt(CursorTick());
        if (tapTempo.Tap(Environment.TickCount64, bar, Model.Time.BeatTicks(bar)) is not { } tempo)
        {
            return EditResult.DoneSaying(KeySentences.TapTempoHint);
        }

        tappedTempo = tempo;
        tapSettleTimer ??= new DispatcherTimer();
        tapSettleTimer.Interval = TimeSpan.FromMilliseconds(tapTempo.SettleAfterMilliseconds);
        tapSettleTimer.Tick -= SetTappedTempo;
        tapSettleTimer.Tick += SetTappedTempo;
        tapSettleTimer.Stop();
        tapSettleTimer.Start();
        return EditResult.DoneSaying(tapTempo.NoticeOf(tempo));
    }

    /// <summary>Taps that wait to be set belong to the song they were tapped in: a new song (or closing the roll) drops them, so they never set another song's tempo.</summary>
    private void DropPendingTaps()
    {
        tapSettleTimer?.Stop();
        tapTempo.Reset();
    }

    /// <summary>Taps that wait for the tapping to stop are set at once.</summary>
    public void SetPendingTapsNow()
    {
        if (tapSettleTimer?.IsEnabled == true)
        {
            SetTappedTempo(tapSettleTimer, EventArgs.Empty);
        }
    }

    private void SetTappedTempo(object? sender, EventArgs e)
    {
        tapSettleTimer?.Stop();
        if (Model is null)
        {
            return;
        }

        tapTempo.Reset();
        RunKeyTool(() => TempoAlready.Unless(screen!.Score, tapTempo.FirstBar, tappedTempo, host.ApplyRollTempo));
    }

    /// <summary>The Tap button next to the tempo: the same tap as the Tap tempo line of the menus.</summary>
    [RelayCommand]
    private void TapTheTempo() => RunKeyTool(((IRollViewHost)this).TapTempo);

    /// <summary>The tempo button: the Editor's own Tempo of the bar (Ctrl+M), since a tempo is the song's tempo mark (FR-M22).</summary>
    [RelayCommand]
    private void ChangeTempo() => host.RunEditorAction(EditorAction.Tempo);
}
