using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A whammy bar move of a song that the window's usual graph cannot hold (deeper, higher, starting late, ending early) is shown as it is and kept.</summary>
[Collection(AlphaTabCollection.Name)]
public class WhammySongMoveTests
{
    private const string Song = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 |";

    private static EditorTool Tool => EditorTools.Registry.ForId("whammy-bar")!;

    private static List<(int Offset, int Value)> Parse(string text)
    {
        Assert.True(BendGraph.TryParse(text, out var curve));
        return curve;
    }

    /// <summary>A screen with the cursor on the first note, whose beat has these points (places as a file holds them, also between two steps).</summary>
    private static EditorScreen ScreenWith(params (double Offset, double Value)[] points)
    {
        var score = TestSongs.FromAlphaTex(Song);
        var beat = BeatOf(score);
        foreach (var (offset, value) in points)
        {
            beat.AddWhammyBarPoint(new BendPoint(offset, value));
        }

        var screen = new EditorScreen(new EditorSong(TestSongs.RoundTrip(score), "", SongPlace.New, [], []));
        screen.Selection.SelectNote(NoteAt(screen.Score, GuitarTrack, 0));
        return screen;
    }

    private static Beat BeatOf(Score score) => score.Tracks[GuitarTrack].Staves[0].Bars[0].Voices[0].Beats[0];

    private static string ReadBack(Score score) =>
        BendGraph.TextOf((BeatOf(score).WhammyBarPoints ?? []).Select(point => ((int)Math.Round(point.Offset), (int)Math.Round(point.Value))).Distinct());

    /// <summary>The window's values as it opens on the beat; the curve it opens with is checked here.</summary>
    private static ToolValues Opened(EditorScreen screen, string expectedCurve)
    {
        var start = Tool.StartWith!(screen);
        Assert.Contains(("curve", expectedCurve), start);
        return start.Aggregate(ToolValues.Defaults(Tool.Fields), (values, entry) => values.With(entry.Key, entry.Text));
    }

    private static void AssertOkChangesNothing(EditorScreen screen, ToolValues values)
    {
        string before = ReadBack(screen.Score);

        var result = Tool.Run(screen, values);

        Assert.False(result.Success);
        Assert.Contains("already", result.Message);
        Assert.Equal(before, ReadBack(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void ARiseOfTwoTones_OpensAsItIs_AsACustomCurve_AndOkChangesNothing()
    {
        var screen = ScreenWith((0, 0), (45, 8), (60, 8));

        var values = Opened(screen, "0:0 45:8 60:8");

        Assert.Equal(WhammyKind.CustomName, values.Text("type"));
        AssertOkChangesNothing(screen, values);
    }

    [Fact]
    public void ADiveOfSixTones_OpensAsItIs_AsACustomCurve_AndOkChangesNothing()
    {
        var screen = ScreenWith((0, 0), (60, -24));

        var values = Opened(screen, "0:0 60:-24");

        Assert.Equal(WhammyKind.CustomName, values.Text("type"));
        AssertOkChangesNothing(screen, values);
    }

    [Fact]
    public void MovingTheLastPointOfALargeMove_LeavesTheOtherHeights_AndIsWritten()
    {
        var screen = ScreenWith((0, 0), (45, 8), (60, 8));
        var values = Opened(screen, "0:0 45:8 60:8");
        var graph = BendGraph.For(WhammySettings.LowestQuarters, WhammySettings.HighestQuarters, Parse(values.Text("curve")));
        graph.Load(Parse(values.Text("curve")), keepsEndPlaces: true);

        Assert.True(graph.Move(2, 60, 6));
        var result = Tool.Run(screen, values.With("curve", graph.ToText()));

        Assert.True(result.Success, result.Message);
        Assert.Equal("0:0 45:8 60:6", ReadBack(screen.Score));
    }

    [Theory]
    [InlineData("0:0 45:8 60:8", -12, 8, false)]
    [InlineData("0:0 60:-24", -24, 4, false)]
    [InlineData("0:0 60:-13", -16, 4, false)]
    [InlineData("0:0 60:-4", -12, 4, true)]
    public void TheGraph_GrowsToTheNextWholeTone_OnlyForALargerMove(string curve, int lowest, int highest, bool drawsQuarterLines)
    {
        var graph = BendGraph.For(WhammySettings.LowestQuarters, WhammySettings.HighestQuarters, Parse(curve));

        Assert.Equal((lowest, highest, drawsQuarterLines), (graph.Lowest, graph.Highest, graph.DrawsQuarterLines));
    }

    [Fact]
    public void AShortDip_KeepsWhereItEnds_OkChangesNothing_AndAnotherDepthKeepsTheEnd()
    {
        var screen = ScreenWith((0, 0), (6.6, -4), (9, -4), (15, 0));
        var values = Opened(screen, "0:0 5:-4 10:-4 15:0");
        AssertOkChangesNothing(screen, values);

        var result = Tool.Run(screen, values.With("curve", "0:0 5:-8 10:-8 15:0"));

        Assert.True(result.Success, result.Message);
        Assert.Equal("0:0 5:-8 10:-8 15:0", ReadBack(screen.Score));
        Assert.Equal("0:0 5:-8 10:-8 15:0", ReadBack(TestSongs.RoundTrip(screen.Score)));
    }

    [Fact]
    public void ALateDive_StaysLate()
    {
        var screen = ScreenWith((30, 0), (60, -3));
        var values = Opened(screen, "30:0 60:-3");
        AssertOkChangesNothing(screen, values);

        var result = Tool.Run(screen, values.With("curve", "30:0 60:-4"));

        Assert.True(result.Success, result.Message);
        Assert.Equal("30:0 60:-4", ReadBack(TestSongs.RoundTrip(screen.Score)));
    }

    [Theory]
    [InlineData("0:0 2:-4", "0:0 5:-4")]
    [InlineData("58:0 60:-4", "55:0 60:-4")]
    [InlineData("55:0 57:-4 60:0", "50:0 55:-4 60:0")]
    public void AVeryQuickMove_HasItsEndsOneStepApart_AndRoomForAMiddlePoint(string curve, string expected)
    {
        var graph = new BendGraph(WhammySettings.LowestQuarters, WhammySettings.HighestQuarters);

        graph.Load(Parse(curve), keepsEndPlaces: true);

        Assert.Equal(expected, graph.ToText());
        Assert.Equal("", WhammyKind.Problem(graph.Points));
    }

    [Fact]
    public void OutsideALateMove_TheGraphHoldsTheEndHeights_AndTakesNoPointThere()
    {
        var graph = new BendGraph(WhammySettings.LowestQuarters, WhammySettings.HighestQuarters);
        graph.Load(Parse("15:-2 45:-4"), keepsEndPlaces: true);

        Assert.Equal((-2.0, -4.0), (graph.ValueAt(0), graph.ValueAt(60)));
        Assert.Equal(-1, graph.Add(5, -2));
        Assert.Equal(-1, graph.Add(55, -4));
        Assert.Equal("15:-2 45:-4", graph.ToText());
    }

    [Fact]
    public void TheWindow_MakesItsGraphFromTheCurveItOpensWith()
    {
        string dialog = AppSource.File("ToolDialog.Graph.cs");

        Assert.Contains("BendGraph.For(field.Min, field.Max, opened)", dialog, StringComparison.Ordinal);
        Assert.Contains("editor.SetCurve(curve, keepsEndPlaces: true);", dialog, StringComparison.Ordinal);
        Assert.Contains("!graph.DrawsQuarterLines", AppSource.File("BendGraphControl.cs"), StringComparison.Ordinal);
    }
}
