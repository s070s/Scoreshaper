using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollRulerTests
{
    private const int Quarter = 960;
    private const int Bar = Quarter * 4;
    private const double GridWidth = 960;
    private const string FourBars = "\\tempo 120 . :4 1.6 2.6 3.6 4.6 | 5.6 5.6 5.6 5.6 | 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 |";

    private readonly Score score = TestSongs.FromAlphaTex(FourBars);
    private readonly RollTimeMap time;
    private readonly RollViewport view;
    private readonly RollRulerDrag drag = new();

    public PianoRollRulerTests()
    {
        time = RollTimeMap.From(score);
        view = new RollViewport { Width = RollViewport.KeyColumnWidth + GridWidth, Height = 400, BeatWidth = 60 };
        view.SetSong(time);
    }

    private double X(long tick) => view.XOf(tick);

    private static RollRulerSettings Snapping(RollTimeRange? loop = null) => new(loop, Quarter, true);

    // ----- Click: the play position (FR-M04) -----

    [Fact]
    public void Click_PutsThePlayPositionOnTheNearestGridLine()
    {
        drag.Press(X(Quarter + 100), view, time, Snapping());

        var result = drag.Release(X(Quarter + 100), placesFreely: false);

        Assert.Equal(new RollRulerResult(RollRulerAction.MovePlay, Quarter), result);
        Assert.False(drag.IsActive);
    }

    [Fact]
    public void Click_WithAlt_KeepsTheExactTick()
    {
        drag.Press(X(Quarter + 100), view, time, Snapping());

        var result = drag.Release(X(Quarter + 100), placesFreely: true);

        Assert.Equal(Quarter + 100, result.Tick);
    }

    [Fact]
    public void Click_WithSnapOff_KeepsTheExactTick()
    {
        drag.Press(X(Quarter + 100), view, time, new RollRulerSettings(null, Quarter, false));

        Assert.Equal(Quarter + 100, drag.Release(X(Quarter + 100), placesFreely: false).Tick);
    }

    [Fact]
    public void Click_ThatMovesUnderTheDragLimit_IsStillAClick()
    {
        drag.Press(X(Bar), view, time, Snapping());

        drag.Move(X(Bar) + RollRulerDrag.DragThresholdPixels - 1, placesFreely: false);
        var result = drag.Release(X(Bar), placesFreely: false);

        Assert.Equal(RollRulerAction.MovePlay, result.Action);
        Assert.Null(drag.Preview);
    }

    // ----- Drag: the time selection (FR-D07) -----

    [Fact]
    public void Drag_SelectsTimeSnappedToTheGrid()
    {
        drag.Press(X(Quarter - 100), view, time, Snapping());

        var result = drag.Release(X((3 * Quarter) + 100), placesFreely: false);

        Assert.Equal(RollRulerAction.SelectTime, result.Action);
        Assert.Equal(new RollTimeRange(Quarter, 3 * Quarter), result.Range);
    }

    [Fact]
    public void Drag_WithAlt_SelectsTheExactTicks()
    {
        drag.Press(X(Quarter - 100), view, time, Snapping());

        var result = drag.Release(X((3 * Quarter) + 100), placesFreely: true);

        Assert.Equal(new RollTimeRange(Quarter - 100, (3 * Quarter) + 100), result.Range);
    }

    [Fact]
    public void Drag_RightToLeft_PutsTheEarlierTickFirst()
    {
        drag.Press(X(3 * Quarter), view, time, Snapping());

        var result = drag.Release(X(Quarter), placesFreely: false);

        Assert.Equal(new RollTimeRange(Quarter, 3 * Quarter), result.Range);
    }

    [Fact]
    public void Drag_ShowsAPreviewWhileItGoes()
    {
        drag.Press(X(Quarter), view, time, Snapping());

        drag.Move(X(2 * Quarter), placesFreely: false);

        Assert.Equal(new RollTimeRange(Quarter, 2 * Quarter), drag.Preview);
        Assert.False(drag.IsLoopDrag);
    }

    [Fact]
    public void Drag_PastTheEndOfTheSong_StopsAtTheEnd()
    {
        drag.Press(X(3 * Bar), view, time, Snapping());

        var result = drag.Release(X(10 * Bar), placesFreely: false);

        Assert.Equal(new RollTimeRange(3 * Bar, 4 * Bar), result.Range);
    }

    [Fact]
    public void Drag_ThatEndsOnTheSameGridLine_SelectsNothing()
    {
        drag.Press(X(Quarter - 200), view, time, Snapping());

        var result = drag.Release(X(Quarter + 200), placesFreely: false);

        Assert.Equal(RollRulerAction.None, result.Action);
    }

    [Fact]
    public void Cancel_EndsTheDragWithNothingDone()
    {
        drag.Press(X(Quarter), view, time, Snapping());
        drag.Move(X(3 * Quarter), placesFreely: false);

        drag.Cancel();

        Assert.False(drag.IsActive);
        Assert.Null(drag.Preview);
        Assert.Equal(RollRulerAction.None, drag.Release(X(3 * Quarter), false).Action);
    }

    // ----- Loop flags (FR-M05, FR-M06) -----

    [Fact]
    public void DragFromTheEndFlag_MovesTheLoopsEnd()
    {
        var loop = new RollTimeRange(0, Bar);
        drag.Press(X(Bar) + 3, view, time, Snapping(loop));

        drag.Move(X(2 * Bar) + 3, placesFreely: false);
        var result = drag.Release(X(2 * Bar) + 3, placesFreely: false);

        Assert.True(!drag.IsActive);
        Assert.Equal(RollRulerAction.MoveLoop, result.Action);
        Assert.Equal(new RollTimeRange(0, 2 * Bar), result.Range);
    }

    [Fact]
    public void DragFromTheStartFlag_MovesTheLoopsStart_AndShowsTheLoopAsPreview()
    {
        var loop = new RollTimeRange(Bar, 3 * Bar);
        drag.Press(X(Bar) - 2, view, time, Snapping(loop));

        drag.Move(X(Quarter * 6), placesFreely: false);

        Assert.True(drag.IsLoopDrag);
        Assert.Equal(new RollTimeRange(6 * Quarter, 3 * Bar), drag.Preview);
    }

    [Fact]
    public void DragFlagPastTheOtherFlag_KeepsTheEarlierEndFirst()
    {
        var loop = new RollTimeRange(Bar, 2 * Bar);
        drag.Press(X(Bar), view, time, Snapping(loop));

        var result = drag.Release(X(3 * Bar), placesFreely: false);

        Assert.Equal(new RollTimeRange(2 * Bar, 3 * Bar), result.Range);
    }

    [Fact]
    public void ClickOnAFlag_ChangesNothing()
    {
        var loop = new RollTimeRange(0, Bar);
        drag.Press(X(Bar), view, time, Snapping(loop));

        Assert.Equal(RollRulerAction.None, drag.Release(X(Bar), placesFreely: false).Action);
    }

    [Fact]
    public void FarFromTheFlags_ADragSelectsTimeInsteadOfMovingTheLoop()
    {
        var loop = new RollTimeRange(0, Bar);
        drag.Press(X(2 * Bar), view, time, Snapping(loop));

        var result = drag.Release(X(3 * Bar), placesFreely: false);

        Assert.Equal(RollRulerAction.SelectTime, result.Action);
    }

    [Fact]
    public void IsOnFlag_IsTrueNearAFlagAndFalseAwayFromIt()
    {
        var loop = new RollTimeRange(Bar, 2 * Bar);

        Assert.True(RollRulerDrag.IsOnFlag(view, loop, X(Bar) + RollRulerDrag.FlagGrabPixels));
        Assert.False(RollRulerDrag.IsOnFlag(view, loop, X(Bar) + RollRulerDrag.FlagGrabPixels + 2));
        Assert.False(RollRulerDrag.IsOnFlag(view, null, X(Bar)));
    }

    // ----- Loop rules (FR-M07, FR-M26) -----

    [Fact]
    public void WhenSwitchedOn_ATimeSelectionIsTheLoopExactly()
    {
        var selection = new RollTimeRange(3 * Quarter, Quarter);

        var loop = RollLoopRules.WhenSwitchedOn(selection, new RollTimeRange(0, Bar), time);

        Assert.Equal(new RollTimeRange(Quarter, 3 * Quarter), loop);
    }

    [Fact]
    public void WhenSwitchedOn_WithoutASelection_KeepsTheFlagsElseTakesTheWholeSong()
    {
        var flags = new RollTimeRange(Bar, 2 * Bar);

        Assert.Equal(flags, RollLoopRules.WhenSwitchedOn(null, flags, time));
        Assert.Equal(new RollTimeRange(0, 4 * Bar), RollLoopRules.WhenSwitchedOn(null, null, time));
        Assert.Null(RollLoopRules.WhenSwitchedOn(null, null, RollTimeMap.From(new Score())));
    }

    [Fact]
    public void WhenSwitchedOn_AnEmptySelection_IsNotALoop()
    {
        Assert.Equal(new RollTimeRange(0, 4 * Bar), RollLoopRules.WhenSwitchedOn(new RollTimeRange(Bar, Bar), null, time));
    }

    [Fact]
    public void Bar_AndToEnd_GiveTheBarsAndTheRestOfTheSong()
    {
        Assert.Equal(new RollTimeRange(2 * Bar, 3 * Bar), RollLoopRules.Bar(time, 2));
        Assert.Null(RollLoopRules.Bar(time, 4));
        Assert.Equal(new RollTimeRange(Bar, 4 * Bar), RollLoopRules.ToEnd(time, Bar + 500));
    }

    [Fact]
    public void KeptInside_CutsALoopToTheSongAndDropsOneThatLeftIt()
    {
        Assert.Equal(new RollTimeRange(Bar, 4 * Bar), RollLoopRules.KeptInside(new RollTimeRange(Bar, 9 * Bar), time));
        Assert.Null(RollLoopRules.KeptInside(new RollTimeRange(5 * Bar, 9 * Bar), time));
        Assert.Null(RollLoopRules.KeptInside(null, time));
    }

    // ----- Notes in the time selection (FR-D07) -----

    [Fact]
    public void NotesIn_ATimeSelection_AreTheNotesThatStartInsideIt()
    {
        var model = RollModel.Build(score, 0, 0);

        var items = RollLoopRules.NotesIn(model, new RollTimeRange(Quarter, 3 * Quarter));

        long[] expectedStarts = [Quarter, 2 * Quarter];
        Assert.Equal(expectedStarts, items.Select(item => model.Find(item)!.Start).ToArray());
    }

    [Fact]
    public void NotesIn_ANoteThatStartedBeforeTheSelection_IsNotTaken()
    {
        var model = RollModel.Build(score, 0, 0);

        var items = RollLoopRules.NotesIn(model, new RollTimeRange(Quarter + 100, Quarter + 200));

        Assert.Empty(items);
    }

    [Fact]
    public void TimeSelectionStartsAndEndsHere_MakeTheStretchFromTheFirstBeatThroughTheLast()
    {
        const long Beat = 960;
        const long Bar = 4 * Beat;
        var startsAtBar2 = RollLoopRules.WithEnd(null, new RollTimeRange(Bar, Bar + Beat), isStart: true);
        var lastBeatOfBar4 = new RollTimeRange((4 * Bar) - Beat, 4 * Bar);

        var stretch = RollLoopRules.WithEnd(startsAtBar2, lastBeatOfBar4, isStart: false);

        Assert.Equal(new RollTimeRange(Bar, Bar + Beat), startsAtBar2);
        Assert.Equal(new RollTimeRange(Bar, 4 * Bar), stretch);
        Assert.Equal(new RollTimeRange(2 * Bar, 4 * Bar), RollLoopRules.WithEnd(stretch, new RollTimeRange(2 * Bar, (2 * Bar) + Beat), isStart: true));
        // An end before the start there is begins a new stretch of that beat alone.
        Assert.Equal(new RollTimeRange(0, Beat), RollLoopRules.WithEnd(stretch, new RollTimeRange(0, Beat), isStart: false));
    }
}
