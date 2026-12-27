using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollViewportTests
{
    private const int Quarter = 960;
    private const int FourFourBar = Quarter * 4;
    private const int LowE = 40;
    private const double Tolerance = 1e-6;

    /// <summary>Twenty bars of 4/4 (76,800 ticks); the first bar has the notes E, F#, G, E.</summary>
    private static readonly string TwentyBars =
        "\\title \"T\" . :4 0.6 2.6 3.6 0.6 | " + string.Concat(Enumerable.Repeat("r r r r | ", 19));

    private static RollModel BuildModel(string alphaTex) => RollModel.Build(TestSongs.FromAlphaTex(alphaTex), 0, 0);

    /// <summary>The note grid of the test viewports is 400 pixels high, whatever the ruler (with its section strip) takes on top.</summary>
    private const double GridHeight = 400;

    private static RollViewport ViewportFor(RollModel model)
    {
        var view = new RollViewport { Width = 848, Height = RollViewport.RulerHeight + GridHeight };
        view.SetSong(model.Time);
        return view;
    }

    private static List<RollNote> AllNotes(RollModel model) =>
        [.. Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar)];

    [Fact]
    public void DrumHitWidth_IsAtMostHalfAGridStep_ButNeverUnderTheMinimumNoteWidth()
    {
        var view = ViewportFor(BuildModel(TwentyBars));

        // 60 pixels a beat and rows of 14: a sixteenth is 15 pixels wide.
        Assert.Equal(14, RollHitTest.DrumHitWidth(view));

        view.GridStepTicks = Quarter / 4;
        Assert.Equal(7.5, RollHitTest.DrumHitWidth(view), Tolerance);

        view.GridStepTicks = Quarter / 16;
        Assert.Equal(RollHitTest.MinNoteWidth, RollHitTest.DrumHitWidth(view));

        view.GridStepTicks = Quarter * 4;
        Assert.Equal(14, RollHitTest.DrumHitWidth(view));
    }

    [Fact]
    public void Start_HasTheSpecifiedSizesAndZoom()
    {
        var view = ViewportFor(BuildModel(TwentyBars));

        Assert.Equal(60, view.BeatWidth);
        Assert.Equal(14, view.RowHeight);
        Assert.Equal(48, RollViewport.KeyColumnWidth);
        Assert.Equal(800, view.GridWidth);
        Assert.Equal(400, view.GridHeight);
        Assert.Equal(1, view.Scale);
    }

    [Fact]
    public void TickAndX_RoundTrip()
    {
        var view = ViewportFor(BuildModel(TwentyBars));
        view.ScrollTick = 1920;

        Assert.Equal(48, view.XOf(1920), Tolerance);
        Assert.Equal(108, view.XOf(1920 + Quarter), Tolerance);
        foreach (long tick in new long[] { 1920, 5000, 20000 })
        {
            Assert.Equal(tick, view.TickAt(view.XOf(tick)));
        }
    }

    [Fact]
    public void PitchAndY_RoundTrip()
    {
        var view = ViewportFor(BuildModel(TwentyBars));
        view.TopPitch = 80;

        Assert.Equal(RollViewport.RulerHeight, view.YOf(80), Tolerance);
        Assert.Equal(RollViewport.RulerHeight + 14, view.YOf(79), Tolerance);
        foreach (int pitch in new[] { 80, 70, 60, 55 })
        {
            Assert.Equal(pitch, view.PitchAt(view.YOf(pitch)));
            Assert.Equal(pitch, view.PitchAt(view.YOf(pitch) + 13.5));
        }
    }

    [Fact]
    public void VisibleRanges_MatchTheGrid()
    {
        var view = ViewportFor(BuildModel(TwentyBars));
        view.TopPitch = 80;

        var (fromTick, toTick) = view.VisibleTicks;
        var (low, high) = view.VisiblePitches;

        Assert.Equal(0, fromTick);
        Assert.Equal(Quarter * 800 / 60, toTick);
        Assert.Equal(80, high);
        Assert.Equal(80 - 28, low);
    }

    [Fact]
    public void ZoomTimeAt_KeepsTheTickUnderTheMouse()
    {
        var view = ViewportFor(BuildModel(TwentyBars));
        view.ScrollTick = 10000;
        const double mouseX = 300;
        long tickBefore = view.TickAt(mouseX);

        view.ZoomTimeAt(mouseX, 2);

        Assert.Equal(120, view.BeatWidth, Tolerance);
        Assert.InRange(view.TickAt(mouseX), tickBefore - 1, tickBefore + 1);
        Assert.InRange(view.XOf(tickBefore), mouseX - 1, mouseX + 1);
    }

    [Fact]
    public void ZoomTimeAt_StopsAtTheWholeSongAndAtOneBeatAcrossTheGrid()
    {
        var view = ViewportFor(BuildModel(TwentyBars));

        view.ZoomTimeAt(100, 1000);
        Assert.Equal(800, view.BeatWidth, Tolerance);

        view.ZoomTimeAt(100, 0.0001);
        double wholeSongBeatWidth = 800.0 * Quarter / (20 * FourFourBar);
        Assert.Equal(wholeSongBeatWidth, view.BeatWidth, Tolerance);
        Assert.Equal(0, view.ScrollTick);
    }

    [Fact]
    public void ZoomPitchAt_KeepsThePitchUnderTheMouse()
    {
        var view = ViewportFor(BuildModel(TwentyBars));
        view.TopPitch = 90;
        const double mouseY = 200;
        int pitchBefore = view.PitchAt(mouseY);

        view.ZoomPitchAt(mouseY, 2);

        Assert.Equal(28, view.RowHeight, Tolerance);
        Assert.Equal(pitchBefore, view.PitchAt(mouseY));
    }

    [Fact]
    public void ZoomPitchAt_StopsAtSixAndSixtyPixels()
    {
        var view = ViewportFor(BuildModel(TwentyBars));

        view.ZoomPitchAt(100, 100);
        Assert.Equal(60, view.RowHeight);

        view.ZoomPitchAt(100, 0.001);
        Assert.Equal(6, view.RowHeight);
    }

    [Fact]
    public void ScrollBy_MovesAndStopsAtTheEdges()
    {
        var view = ViewportFor(BuildModel(TwentyBars));
        view.TopPitch = 80;

        view.ScrollBy(60, 28);
        Assert.Equal(Quarter, view.ScrollTick);
        Assert.Equal(78, view.TopPitch, Tolerance);

        view.ScrollBy(-100000, -100000);
        Assert.Equal(0, view.ScrollTick);
        Assert.Equal(RollViewport.MaxPitch, view.TopPitch);

        view.ScrollBy(100000000, 100000000);
        long songEnd = 20 * FourFourBar;
        long visibleTicks = view.VisibleTicks.To - view.VisibleTicks.From;
        Assert.Equal(songEnd + (2 * FourFourBar) - visibleTicks, view.ScrollTick);
        Assert.Equal((400.0 / 14) - 1, view.TopPitch, Tolerance);
        Assert.Equal(0, view.VisiblePitches.Low);
    }

    [Fact]
    public void FitTo_WithNotes_ShowsAllWithRoomAround()
    {
        var model = BuildModel(TwentyBars);
        var view = ViewportFor(model);

        view.FitTo(AllNotes(model), model.Time);

        var (fromTick, toTick) = view.VisibleTicks;
        var (low, high) = view.VisiblePitches;
        Assert.True(fromTick <= -0 && toTick >= FourFourBar + Quarter, "a beat of room on both sides");
        Assert.True(low <= LowE - 1, "a row below");
        Assert.True(high >= LowE + 3 + 1, "a row above");
        Assert.True(view.XOf(0) >= RollViewport.KeyColumnWidth);
        foreach (var note in AllNotes(model))
        {
            Assert.InRange(view.YOf(note.Pitch), RollViewport.RulerHeight, 424 - view.RowHeight);
        }
    }

    [Fact]
    public void FitTo_WithoutNotes_ShowsBarsOneToFourAroundMiddleC()
    {
        var model = BuildModel(TwentyBars);
        var view = ViewportFor(model);

        view.FitTo([], model.Time);

        var (fromTick, toTick) = view.VisibleTicks;
        Assert.Equal(0, fromTick);
        Assert.InRange(toTick, 4 * FourFourBar, (4 * FourFourBar) + 100);
        Assert.InRange(view.YOf(60), RollViewport.RulerHeight, 424);
        Assert.InRange(view.PitchAt(RollViewport.RulerHeight + (view.GridHeight / 2)), 59, 60);
    }

    [Fact]
    public void CenterOn_PutsTickAndPitchInTheMiddleOfTheGrid()
    {
        var view = ViewportFor(BuildModel(TwentyBars));

        view.CenterOn(30000, 64);

        double middleX = RollViewport.KeyColumnWidth + (view.GridWidth / 2);
        double middleY = RollViewport.RulerHeight + (view.GridHeight / 2);
        Assert.InRange(view.TickAt(middleX), 29990, 30010);
        Assert.Equal(64, view.PitchAt(middleY));
        Assert.InRange(view.YOf(64) + (view.RowHeight / 2), middleY - 0.01, middleY + 0.01);
    }

    [Fact]
    public void LaneHeight_ShrinksTheGrid()
    {
        var view = ViewportFor(BuildModel(TwentyBars));

        view.LaneHeight = 100;

        Assert.Equal(300, view.GridHeight);
        Assert.Equal(RollViewport.RulerHeight + 300, view.LaneTop);
    }

    private static RollViewport WideView(double beatWidth)
    {
        var song = "\\title \"T\" . :4 0.6 r r r | " + string.Concat(Enumerable.Repeat("r r r r | ", 39));
        var view = ViewportFor(BuildModel(song));
        view.Width = RollViewport.KeyColumnWidth + 2000;
        view.BeatWidth = beatWidth;
        return view;
    }

    [Theory]
    [InlineData(60)]
    [InlineData(388)]
    [InlineData(640)]
    [InlineData(1840)]
    public void ScrollBy_InManySmallSteps_MovesAsFarAsTheMouse(double beatWidth)
    {
        var view = WideView(beatWidth);
        view.ScrollTick = 10000;

        for (int step = 0; step < 100; step++)
        {
            view.ScrollBy(1, 0);
        }

        double movedPixels = (view.ScrollTick - 10000) * view.PixelsPerTick;
        Assert.InRange(movedPixels, 100 - view.PixelsPerTick, 100 + view.PixelsPerTick);

        for (int step = 0; step < 100; step++)
        {
            view.ScrollBy(-1, 0);
        }

        Assert.InRange(view.ScrollTick, 9999, 10001);
    }

    [Fact]
    public void ScrollBy_AfterAStopAtTheStart_MovesBackAtOnce()
    {
        var view = WideView(388);
        view.ScrollBy(-50, 0);

        view.ScrollBy(1, 0);

        Assert.Equal(2, view.ScrollTick);
    }
}
