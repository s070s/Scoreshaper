using System.IO.Compression;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The bend graph (SS-ISS-BEND-GRAPH-CORE): Guitar Pro's grid snaps the points, each preset makes its points, a curve is written as the note's bend points, read back, and undone.</summary>
[Collection(AlphaTabCollection.Name)]
public class BendGraphTests
{
    private const string Song = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 |";
    private const int WideLimitUp = 6;
    private const string WholeNote = "\\title \"T\" . \\track \"G\" :1 5.6 |";
    private const int Centre = 8192;
    private const int TwoSemitones = 2 * BendCurve.WheelPerSemitone;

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

        Assert.Equal("0:5 30:2 60:3", graph.ToText());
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

    /// <summary>What the note keeps of each preset, in the song and in a saved file: a flat end or start is left out and the point before or after it has its own place.</summary>
    public static TheoryData<string, string> PresetsInTheSong => new()
    {
        { "Bend", "0:0 15:4" },
        { "Bend and release", "0:0 30:4 60:0" },
        { "Release", "0:4 60:0" },
        { "Pre-bend", "0:4 60:4" },
        { "Pre-bend and release", "30:4 60:0" },
        { "Pre-bend and bend", "0:2 15:4" },
    };

    [Theory]
    [MemberData(nameof(PresetsAtOneTone))]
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
    [InlineData("0:2 20:4 40:4 60:2", "0:2 20:4 40:4 60:2")]
    [InlineData("0:2 20:4 40:4 60:0", "0:2 60:0")]
    [InlineData("0:0 20:4 40:4 60:2", "0:0 20:4 40:4 60:2")]
    [InlineData("0:0 15:4 30:6 60:6", "0:0 30:6")]
    [InlineData("0:3 20:3 40:5 60:5", "20:3 40:5")]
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
        Assert.Equal("0:2 15:4 60:4", ReadBack(score, 1));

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

        Assert.Equal("0:0 15:4 60:4", ReadBack(score));
    });

    // ----- A bend that arrives early and is held keeps its shape -----

    private static string Stored(Score score) => string.Join(' ', (NoteAt(score, GuitarTrack, 0).BendPoints ?? [])
        .Select(point => FormattableString.Invariant($"{point.Offset:0.#}:{point.Value:0.#}")));

    private static int WheelAt(Score score, long tick) => BendCurveTests.WheelOf(score).Last(wheel => wheel.Time <= tick).Value;

    [Fact]
    public void TheBendKind_ReachesItsTopAfterAQuarterOfTheNote_AlsoAfterASave()
    {
        var score = TestSongs.FromAlphaTex(WholeNote);

        AssertKeptByASaveAndUndoneByUndo(score, new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.Default), Stored);
        Assert.True(new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.Default).Apply(score).Success);

        foreach (var song in new[] { score, TestSongs.RoundTrip(score) })
        {
            Assert.InRange(WheelAt(song, 480), Centre + 400, Centre + 624);
            Assert.Equal(Centre + TwoSemitones, WheelAt(song, 960));
            Assert.Equal(Centre + TwoSemitones, WheelAt(song, 3700));
        }
    }

    private static string BendPointsOf(Bar bar) => string.Join(",", bar.Voices[0].Beats[0].Notes[0].BendPoints!
        .Select(point => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Math.Round(point.Offset)}:{Math.Round(point.Value)}")));

    [Theory]
    [InlineData("0 4 15 6 45 6 60 4", "0:4,15:6,45:6,60:4")]
    [InlineData("0 4 30 0 60 4", "0:4,60:4")]
    // The dip lies farther from the start than the rise: the rise is what can be kept.
    [InlineData("0 4 15 0 30 6 45 6 60 4", "0:4,30:6,45:6,60:4")]
    public void ABendPushedUpFromARaisedStart_StaysThroughLoadingAnEditAndASave(string written, string kept)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . :1 3.3{{be ({written})}} |");
        var bar = score.Tracks[0].Staves[0].Bars[0];

        BendSimplifier.Fix(score);
        BarRules.Finish([bar]);

        Assert.Equal(kept, BendPointsOf(bar));
        var reopened = ScoreReader.Load(TestSongs.ToGuitarProBytes(score));
        Assert.Equal(kept, BendPointsOf(reopened.Tracks[0].Staves[0].Bars[0]));
    }

    [Fact]
    public void ForFile_KeepsTheHigherMiddleOfARaisedBend()
    {
        List<(int Offset, int Value)> curve = [(0, 4), (15, 6), (45, 6), (60, 4)];

        Assert.Equal(curve, BendGraph.ForFile(curve));
    }

    [Fact]
    public void ThePreBendAndReleaseKind_HoldsHalfOfTheNote_ThenFalls_AlsoAfterASave()
    {
        var score = TestSongs.FromAlphaTex(WholeNote);
        var command = new GuitarBendCommand(Beats(GuitarTrack, 0), new GuitarBendSettings(GuitarBendKind.PreBendAndRelease, 4));

        AssertKeptByASaveAndUndoneByUndo(score, command, Stored);
        Assert.True(command.Apply(score).Success);

        foreach (var song in new[] { score, TestSongs.RoundTrip(score) })
        {
            Assert.Equal(Centre + TwoSemitones, WheelAt(song, 0));
            Assert.Equal(Centre + TwoSemitones, WheelAt(song, 1900));
            Assert.InRange(WheelAt(song, 2880), Centre + 448, Centre + 576);
        }

        var roll = RollCurves.Of(NoteAt(score, GuitarTrack, 0))!.Points.Select(point => (point.Tick, point.Value));
        Assert.Equal([(0, TwoSemitones), (1920, TwoSemitones), (3840, 0)], roll);
    }

    /// <summary>A Guitar Pro file of one whole note whose bend has these values (25 for a quarter tone) and places (percent of the note), as Guitar Pro writes them.</summary>
    private static byte[] FileWithBend(int start, int middle, int end, int firstMiddlePlace, int secondMiddlePlace, int endPlace)
    {
        var score = TestSongs.FromAlphaTex(WholeNote);
        var note = NoteAt(score, GuitarTrack, 0);
        note.BendType = AlphaTab.Model.BendType.Custom;
        note.AddBendPoint(new AlphaTab.Model.BendPoint(0, 0));
        note.AddBendPoint(new AlphaTab.Model.BendPoint(60, 4));

        var file = new MemoryStream();
        file.Write(TestSongs.ToGuitarProBytes(score));
        using (var zip = new ZipArchive(file, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry("Content/score.gpif")!;
            XDocument document;
            using (var reading = entry.Open())
            {
                document = XDocument.Load(reading, LoadOptions.PreserveWhitespace);
            }

            var properties = document.Descendants("Property").First(property => (string?)property.Attribute("name") == "BendOriginValue").Parent!;
            var values = new (string Name, int Value)[]
            {
                ("BendOriginValue", start), ("BendOriginOffset", 0), ("BendMiddleValue", middle), ("BendMiddleOffset1", firstMiddlePlace),
                ("BendMiddleOffset2", secondMiddlePlace), ("BendDestinationValue", end), ("BendDestinationOffset", endPlace),
            };
            foreach (var (name, value) in values)
            {
                properties.Elements("Property").Where(property => (string?)property.Attribute("name") == name).Remove();
                properties.Add(new XElement("Property", new XAttribute("name", name), new XElement("Float", value)));
            }

            entry.Delete();
            using var writing = zip.CreateEntry("Content/score.gpif").Open();
            document.Save(writing, System.Xml.Linq.SaveOptions.DisableFormatting);
        }

        return file.ToArray();
    }

    [Theory]
    [InlineData(0, 100, 100, 25, 50, 100, "0:0 15:4")]
    [InlineData(100, 100, 0, 25, 50, 100, "30:4 60:0")]
    [InlineData(0, 50, 100, 12, 12, 100, "0:0 60:4")]
    [InlineData(0, 100, 0, 25, 50, 40, "0:0 15:4 30:4 60:0")]
    public void OpeningAFile_TakesThePlaceOfTheEndOrTheStartFromTheMiddlePoints(int start, int middle, int end, int firstMiddlePlace, int secondMiddlePlace, int endPlace, string expected)
    {
        var score = ScoreReader.Load(FileWithBend(start, middle, end, firstMiddlePlace, secondMiddlePlace, endPlace));

        Assert.Equal(expected, Stored(score));
        Assert.Equal(expected, Stored(TestSongs.RoundTrip(score)));
    }

    [Theory]
    [InlineData("0:0 15:4")]
    [InlineData("0:0 12:4")]
    [InlineData("30:4 60:0")]
    [InlineData("0:0 30:4 30:4 60:0")]
    public void OpeningTheBendWindowOnABend_AndPressingOk_ChangesNothing(string bend)
    {
        var score = TestSongs.FromAlphaTex(WholeNote);
        var note = NoteAt(score, GuitarTrack, 0);
        note.BendType = AlphaTab.Model.BendType.Custom;
        Assert.True(BendGraph.TryParse(bend, out var points));
        points.ForEach(point => note.AddBendPoint(new AlphaTab.Model.BendPoint(point.Offset, point.Value)));
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectNote(note);
        var tool = EditorTools.Registry.ForId("guitar-bend")!;
        var values = GuitarBendTool.StartWith(screen).Aggregate(ToolValues.Defaults(tool.Fields), (current, setting) => current.With(setting.Key, setting.Text));

        var result = tool.Run(screen, values);

        Assert.False(result.Success);
        Assert.Contains("have this bend already", result.Message);
        Assert.Equal(bend, Stored(score));
    }

    [Theory]
    [InlineData("0:0 2:4 30:4 60:0", "0:0 5:4 30:4 60:0")]
    [InlineData("0:0 58:3 60:2", "0:0 55:3 60:2")]
    [InlineData("0:4 60:0", "0:4 60:0")]
    [InlineData("0:2 1:0 60:0", "0:2 5:0 60:0")]
    public void Load_KeepsTheHeightsOfTheFirstAndLastPoint(string given, string expected)
    {
        Assert.True(BendGraph.TryParse(given, out var curve));
        var graph = new BendGraph();

        graph.Load(curve);

        Assert.Equal(expected, graph.ToText());
    }

    [Theory]
    [InlineData("0:0 15:4 60:4", "0:0 15:4 60:4")]
    [InlineData("0:0 15:4 30:4 60:0", "0:0 15:4 30:4 60:0")]
    [InlineData("0:0 1:2", "0:0 5:2 60:2")]
    [InlineData("0:2 1:0", "0:2 5:0 60:0")]
    public void OkWithoutAChange_FindsTheBendThere(string onTheNote, string shown)
    {
        var score = TestSongs.FromAlphaTex(Song);
        Assert.True(BendGraph.TryParse(onTheNote, out var points));
        BendSlideExclusion.Write(NoteAt(score, GuitarTrack, 0), points);
        var read = BendGraph.ReadPoints(NoteAt(score, GuitarTrack, 0));
        Assert.Equal(shown, BendGraph.TextOf(read));

        var result = new GuitarBendCommand(Beats(GuitarTrack, 0), GuitarBendSettings.ForCurve(read)).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("already", result.Message);
    }
}
