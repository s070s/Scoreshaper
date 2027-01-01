using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A drag to an edge of the grid scrolls the roll, and what it has crossed follows.</summary>
public class RollEdgeScrollTests
{
    private const int Quarter = 960;
    private const int Bar = Quarter * 4;
    private const string EightBars = "\\title \"T\" . :4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 |";

    private static RollViewport ViewOf(RollTimeMap time)
    {
        var view = new RollViewport { Width = 848, Height = 424, LaneHeight = RollLane.DefaultHeight, BeatWidth = 60 };
        view.SetSong(time);
        return view;
    }

    [Fact]
    public void OnlyAnEdgeScrolls_AndOnlySomeDragsScrollUpAndDown()
    {
        var view = ViewOf(RollTimeMap.From(TestSongs.FromAlphaTex(EightBars)));

        Assert.Equal((0.0, 0.0), RollEdgeScroll.Step(view, 400, 150, scrollsUpDown: true));
        Assert.True(RollEdgeScroll.Step(view, view.Width - 4, 150, scrollsUpDown: true).Dx > 0);
        Assert.True(RollEdgeScroll.Step(view, 400, 0, scrollsUpDown: true).Dy < 0);
        Assert.Equal(0.0, RollEdgeScroll.Step(view, 400, 0, scrollsUpDown: false).Dy);
    }

    [Fact]
    public void ALaneLineReachesTheNotesThatScrollIntoView_WithTheValueOfThePress()
    {
        var score = TestSongs.FromAlphaTex(EightBars);
        var view = ViewOf(RollTimeMap.From(score));
        var gestures = new RollLaneGestures(RollModel.Build(score, 0, 0), view);
        double y = RollLane.YOf(view, 100);
        double edge = view.Width - 4;
        gestures.Press(view.XOf(Quarter / 2), y, RollButton.Left, RollModifiers.None);
        gestures.Move(edge, y, RollModifiers.None);
        int crossedBefore = gestures.Feedback.Preview.Count;

        for (int tick = 0; tick < 3; tick++)
        {
            view.ScrollBy(200, 0);
            gestures.Move(edge, y, RollModifiers.None);
        }

        Assert.True(gestures.Feedback.Preview.Count > crossedBefore, $"{gestures.Feedback.Preview.Count} after {crossedBefore}");
        Assert.All(gestures.Feedback.Preview, entry => Assert.Equal(100, entry.Velocity));
    }

    [Fact]
    public void ARulerDragThatOnlyScrolls_SelectsTime()
    {
        var time = RollTimeMap.From(TestSongs.FromAlphaTex(EightBars));
        var view = ViewOf(time);
        var drag = new RollRulerDrag();
        double x = view.XOf(Bar);
        drag.Press(x, view, time, new RollRulerSettings(null, Quarter, true));

        view.ScrollBy(240, 0);
        drag.Move(x, placesFreely: false);

        Assert.NotNull(drag.Preview);
    }

    [Fact]
    public void TheRollScrollsForTheOtherDragsToo_AndMovesThemWithIt()
    {
        string mouse = AppSource.File("ViewModels", "PianoRollViewModel.Mouse.cs");

        Assert.Contains("RollEdgeScroll.Step(", mouse);
        Assert.Contains("MoveOtherDrag(x, y, modifiers);", mouse);
        Assert.Contains("ScrollWhileAtAnEdge();", mouse);
    }

    [Fact]
    public void TheWheelDuringADrag_MovesTheDragToo()
    {
        string roll = AppSource.File("ViewModels", "PianoRollViewModel.cs");
        string mouse = AppSource.File("ViewModels", "PianoRollViewModel.Mouse.cs");

        Assert.Contains("MoveHeldDrag();", AppSource.Method(roll, "public void Wheel("));
        Assert.Contains("MoveHeldDrag();", AppSource.Method(roll, "public void ScrollSideways("));
        Assert.Contains("MoveHeldDrag();", AppSource.Method(mouse, "private void OnAutoScrollTick()"));
    }
}
