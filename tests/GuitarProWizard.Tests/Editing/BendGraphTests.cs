using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The bend graph (SS-ISS-BEND-GRAPH-CORE): Guitar Pro's grid snaps the points, each preset makes its points, a curve is written as the note's bend points, read back, and undone.</summary>
[Collection(AlphaTabCollection.Name)]
public class BendGraphTests
{
    private const string Song = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 |";
    private const int WideLimitUp = 6;

    public static TheoryData<string, string> PresetsAtOneTone => new()
    {
        { "Bend", "0:0 15:4 60:4" },
        { "Bend and release", "0:0 30:4 60:0" },
        { "Release", "0:4 60:0" },
        { "Pre-bend", "0:4 60:4" },
        { "Pre-bend and release", "0:4 30:4 60:0" },
        { "Pre-bend and bend", "0:2 15:4 60:4" },
    };

    private static BendGraphPreset PresetNamed(string name) => BendGraphPreset.All.Single(preset => preset.Name == name);

    private static string ReadBack(Score score, int beat = 0) => BendGraph.TextOf(BendGraph.ReadPoints(NoteAt(score, GuitarTrack, beat)));

    private static void WithWideLimit(Action check)
    {
        var old = RollBendLimits.OfTrack;
        RollBendLimits.OfTrack = _ => new RollCurveLimit(WideLimitUp, 1);
        try
        {
            check();
        }
        finally
        {
            RollBendLimits.OfTrack = old;
        }
    }

    [Fact]
    public void ThePresetList_HasTheSixCurves_InTheOwnersOrder()
    {
        Assert.Equal(["Bend", "Bend and release", "Release", "Pre-bend", "Pre-bend and release", "Pre-bend and bend"], BendGraphPreset.All.Select(preset => preset.Name));
    }

    [Theory]
    [MemberData(nameof(PresetsAtOneTone))]
    public void EachPreset_MakesItsPoints_AtOneTone(string name, string expected)
    {
        Assert.Equal(expected, BendGraph.TextOf(PresetNamed(name).Points(4)));
    }

    [Theory]
    [InlineData("Bend", 12, "0:0 15:12 60:12")]
    [InlineData("Pre-bend and bend", 12, "0:6 15:12 60:12")]
    [InlineData("Pre-bend and bend", 1, "0:1 15:1 60:1")]
    [InlineData("Bend and release", 1, "0:0 30:1 60:0")]
    public void EachPreset_FollowsTheHeight(string name, int height, string expected)
    {
        Assert.Equal(expected, BendGraph.TextOf(PresetNamed(name).Points(height)));
    }

    [Theory]
    [InlineData(17.4, 5.6, 15, 6)]
    [InlineData(18, 5.4, 20, 5)]
    [InlineData(-10, -3, 0, 0)]
    [InlineData(200, 99, 60, 12)]
    [InlineData(2.4, 0.4, 0, 0)]
    public void APoint_SnapsToTwelveTimeStepsAndQuarterTones(double offset, double value, int snappedOffset, int snappedValue)
    {
        Assert.Equal((snappedOffset, snappedValue), new BendGraph().Snap(offset, value));
    }

    [Fact]
    public void TheHeightRange_IsAParameter_SoALowerRangeSnapsBelowZero()
    {
        var graph = new BendGraph(-8, 4);

        Assert.Equal((30, -8), graph.Snap(30, -9.4));
        Assert.Equal((30, -3), graph.Snap(30, -2.6));
        Assert.Throws<ArgumentException>(() => new BendGraph(3, 3));
    }

    [Fact]
    public void ANewGraph_IsTheDefaultBend()
    {
        Assert.Equal("0:0 15:4 60:4", new BendGraph().ToText());
    }

    [Fact]
    public void Load_Snaps_SortsAndKeepsTheLastOfTwoPointsOnOneSpot_AndSpansTheNote()
    {
        var graph = new BendGraph();

        graph.Load([(31, 2), (14, 5), (16, 7), (50, 3)]);

        Assert.Equal("0:7 30:2 60:3", graph.ToText());
    }

    [Fact]
    public void Load_OfFewerThanTwoPoints_LeavesTheDefaultBend()
    {
        var graph = new BendGraph();
        graph.Load([(0, 0), (60, 8)]);

        graph.Load([(30, 5)]);

        Assert.Equal("0:0 15:4 60:4", graph.ToText());
    }

    [Fact]
    public void AddingAPoint_PutsItInTimeOrder_OnTheGrid_AndRefusesASpotThatHasOne()
    {
        var graph = new BendGraph();
        graph.Load([(0, 0), (60, 0)]);

        Assert.Equal(1, graph.Add(22.5, 6.2));
        Assert.Equal(-1, graph.Add(24, 8));
        Assert.Equal(-1, graph.Add(0, 3));
        Assert.Equal(-1, graph.Add(59, 3));

        Assert.Equal("0:0 25:6 60:0", graph.ToText());
    }

    [Fact]
    public void AFourthPoint_TakesTheHeightOfTheMiddlePoint_AndAFifthIsRefused()
    {
        var graph = new BendGraph();
        graph.Load([(0, 0), (30, 6), (60, 0)]);

        Assert.Equal(1, graph.Add(7, 1));
        Assert.Equal(-1, graph.Add(45, 2));

        Assert.Equal("0:0 5:6 30:6 60:0", graph.ToText());
    }

    [Fact]
    public void TheTwoMiddlePointsOfAFourPointCurve_MoveUpAndDownTogether()
    {
        var graph = new BendGraph();
        graph.Load([(0, 0), (15, 6), (30, 6), (60, 0)]);

        Assert.True(graph.Move(2, 40, 9));
        Assert.Equal("0:0 15:9 40:9 60:0", graph.ToText());

        Assert.True(graph.Move(1, 5, 3));
        Assert.Equal("0:0 5:3 40:3 60:0", graph.ToText());
    }

    [Theory]
    [InlineData("0:0 10:3 30:6 45:2 60:5", "0:0 30:6 60:5")]
    [InlineData("0:0 15:4 30:6 60:6", "0:0 30:6 60:6")]
    [InlineData("0:5 15:1 30:2 45:3 60:0", "0:5 15:1 60:0")]
    [InlineData("0:0 15:4 30:4 60:0", "0:0 15:4 30:4 60:0")]
    public void ACurveAFileCannotKeep_IsCutToItsStartItsFarthestMiddleAndItsEnd(string curve, string expected)
    {
        var graph = new BendGraph();
        Assert.True(BendGraph.TryParse(curve, out var points));

        graph.Load(points);

        Assert.Equal(expected, graph.ToText());
    }

    [Fact]
    public void MovingAPoint_SnapsIt_AndKeepsItOneStepFromItsNeighbours()
    {
        var graph = new BendGraph();
        graph.Load([(0, 0), (30, 4), (60, 0)]);

        Assert.True(graph.Move(1, 41, 7.6));
        Assert.Equal("0:0 40:8 60:0", graph.ToText());

        Assert.True(graph.Move(1, 100, 8));
        Assert.Equal("0:0 55:8 60:0", graph.ToText());

        Assert.True(graph.Move(1, -100, 8));
        Assert.Equal("0:0 5:8 60:0", graph.ToText());
    }

    [Fact]
    public void TheFirstAndLastPoint_OnlyChangeHeight()
    {
        var graph = new BendGraph();

        Assert.True(graph.Move(0, 30, 5));
        Assert.True(graph.Move(2, 0, 2));

        Assert.Equal("0:5 15:4 60:2", graph.ToText());
        Assert.False(graph.Move(0, 0, 5));
        Assert.False(graph.Move(9, 0, 5));
    }

    [Fact]
    public void RemovingAPoint_KeepsAtLeastTwo_AndTheStartAndTheEnd()
    {
        var graph = new BendGraph();

        Assert.False(graph.Remove(0));
        Assert.False(graph.Remove(2));
        Assert.True(graph.Remove(1));
        Assert.False(graph.Remove(1));

        Assert.Equal("0:0 60:4", graph.ToText());
    }

    [Fact]
    public void TheLine_RunsStraightBetweenThePoints()
    {
        var graph = new BendGraph();
        graph.Load([(0, 0), (30, 8), (60, 0)]);

        Assert.Equal(4, graph.ValueAt(15), 6);
        Assert.Equal(8, graph.ValueAt(30), 6);
        Assert.Equal(2, graph.ValueAt(52.5), 6);
        Assert.Equal(8, graph.Peak);
    }

    [Fact]
    public void TheText_ReadsBackToTheSamePoints_AndBadTextIsRefused()
    {
        Assert.True(BendGraph.TryParse("0:0 15:4 60:4", out var curve));
        Assert.Equal("0:0 15:4 60:4", BendGraph.TextOf(curve));
        Assert.False(BendGraph.TryParse("0:0", out _));
        Assert.False(BendGraph.TryParse("0:0 x:4", out _));
        Assert.False(BendGraph.TryParse("0:0 15-4", out _));
        Assert.False(BendGraph.TryParse("", out _));
    }

    [Theory]
    [InlineData("0:0 15:4 60:4", "")]
    [InlineData("0:0 60:0", "flat")]
    [InlineData("5:0 60:4", "start")]
    [InlineData("0:0 30:4", "start")]
    [InlineData("0:0 32:4 60:4", "start")]
    [InlineData("0:0 30:4 20:4 60:4", "start")]
    [InlineData("0:0 30:13 60:4", "start")]
    public void AGraphCurve_IsCheckedBeforeItIsWritten(string text, string expectedWord)
    {
        Assert.True(BendGraph.TryParse(text, out var curve));

        string problem = BendGraph.Problem(curve);

        Assert.Equal(expectedWord.Length == 0, problem.Length == 0);
        Assert.Contains(expectedWord, problem);
    }

    /// <summary>What the note keeps of each preset, in the song and in a saved file: a middle point that only repeats the start or the end height is dropped (the Bend dialog's own kinds are the same).</summary>
    public static TheoryData<string, string> PresetsInTheSong => new()
    {
        { "Bend", "0:0 60:4" },
        { "Bend and release", "0:0 30:4 60:0" },
        { "Release", "0:4 60:0" },
        { "Pre-bend", "0:4 60:4" },
        { "Pre-bend and release", "0:4 60:0" },
        { "Pre-bend and bend", "0:2 60:4" },
    };

    [Theory]
    [MemberData(nameof(PresetsInTheSong))]
    public void EachPreset_IsWrittenAsTheNotesBendPoints_ReadBack_KeptBySave_AndUndone(string name, string expected) => WithWideLimit(() =>
    {
        var score = TestSongs.FromAlphaTex(Song);
        var command = new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.ForCurve(PresetNamed(name).Points(4)));

        string applied = AssertKeptByASaveAndUndoneByUndo(score, command, result => ReadBack(result));

        Assert.Equal(expected, applied);
        Assert.Equal("", ReadBack(score));
    });

    [Theory]
    [MemberData(nameof(PresetsInTheSong))]
    public void ThePointsAPresetLeavesOnTheNote_AreWhatForFileSaysTheNoteKeeps(string name, string expected)
    {
        Assert.Equal(expected, BendGraph.TextOf(BendGraph.ForFile(PresetNamed(name).Points(4))));
    }

    [Theory]
    [InlineData("0:0 20:2 60:4", "0:0 60:4")]
    [InlineData("0:0 20:6 60:2", "0:0 20:6 60:2")]
    [InlineData("0:2 20:4 40:4 60:2", "0:2 60:2")]
    [InlineData("0:0 20:4 40:4 60:2", "0:0 20:4 40:4 60:2")]
    [InlineData("0:0 15:4 30:6 60:6", "0:0 60:6")]
    [InlineData("0:3 20:3 40:5 60:5", "0:3 60:5")]
    public void ForFile_KeepsWhatAGuitarProFileKeeps(string curve, string expected)
    {
        Assert.True(BendGraph.TryParse(curve, out var points));

        Assert.Equal(expected, BendGraph.TextOf(BendGraph.ForFile(points)));
    }

    [Theory]
    [InlineData("0:0 30:6 60:2")]
    [InlineData("0:0 20:6 40:6 60:2")]
    [InlineData("0:0 5:2 55:2 60:0")]
    [InlineData("0:3 60:7")]
    public void ADrawnCurveAFileCanKeep_IsWrittenReadBackExactly_KeptBySave_AndUndone(string curve) => WithWideLimit(() =>
    {
        var score = TestSongs.FromAlphaTex(Song);
        var graph = new BendGraph();
        Assert.True(BendGraph.TryParse(curve, out var points));
        graph.Load(points);

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new GuitarBendCommand(Beats(GuitarTrack, 1), GuitarBendSettings.ForCurve(graph.Points)), result => ReadBack(result, 1));

        Assert.Equal(curve, applied);
        Assert.Equal(graph.Peak, GuitarBendSettings.ForCurve(graph.Points).Quarters);
    });

    [Fact]
    public void TheNotesOwnBend_IsReadIntoTheGraph_OnTheGrid()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var note = NoteAt(score, GuitarTrack, 0);
        note.BendType = AlphaTab.Model.BendType.Custom;
        note.AddBendPoint(new AlphaTab.Model.BendPoint(0, 0));
        note.AddBendPoint(new AlphaTab.Model.BendPoint(14, 3.4));
        note.AddBendPoint(new AlphaTab.Model.BendPoint(60, 40));

        var graph = new BendGraph();
        graph.Load(BendGraph.ReadPoints(note));

        Assert.Equal("0:0 15:3 60:12", graph.ToText());
        Assert.Empty(BendGraph.ReadPoints(NoteAt(score, GuitarTrack, 1)));
    }

    [Fact]
    public void ACurveHigherThanTheTracksLimit_IsRefused_AndTheNoteStaysStraight()
    {
        var score = TestSongs.FromAlphaTex(Song);

        var result = new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.ForCurve(PresetNamed("Bend").Points(8))).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("", ReadBack(score));
    }

    [Fact]
    public void AFlatCurve_IsRefused()
    {
        var score = TestSongs.FromAlphaTex(Song);

        var result = new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.ForCurve([(0, 0), (60, 0)])).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("flat", result.Message);
    }

    [Fact]
    public void ADrawnCurve_IsOneUndoStep_NamedInPlainWords() => WithWideLimit(() =>
    {
        var score = TestSongs.FromAlphaTex(Song);
        var history = new EditHistory(score);

        Assert.True(history.Do(new GuitarBendCommand(Beats(GuitarTrack, 0, 1), GuitarBendSettings.ForCurve(PresetNamed("Pre-bend and bend").Points(4)))).Success);
        Assert.Equal("Undo Add bend", history.UndoText);
        Assert.Equal("0:2 60:4", ReadBack(score, 1));

        history.Undo();

        Assert.Equal("", ReadBack(score, 0));
        Assert.Equal("", ReadBack(score, 1));
        Assert.Equal(0, history.UndoSteps);
    });

    [Fact]
    public void ACurveDrawnOverABend_ReplacesIt_AndUndoPutsTheBendBack() => WithWideLimit(() =>
    {
        var score = TestSongs.FromAlphaTex(Song);
        Assert.True(new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.Default).Apply(score).Success);
        var command = new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.ForCurve(PresetNamed("Bend and release").Points(6)));

        Assert.True(command.Apply(score).Success);
        Assert.Equal("0:0 30:6 60:0", ReadBack(score));

        command.Undo(score);

        Assert.Equal("0:0 60:4", ReadBack(score));
    });
}
