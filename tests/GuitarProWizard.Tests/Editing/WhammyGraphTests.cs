using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The whammy bar graph (SS-ISS-WHAMMY-GRAPH): the bend graph on a grid that dips below zero, Guitar Pro 8's whammy presets, a curve written as the beat's whammy points, read back, kept by a save, and undone.</summary>
[Collection(AlphaTabCollection.Name)]
public class WhammyGraphTests
{
    private const string Song = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 |";
    private const string PianoSong = "\\title \"T\" . \\track \"P\" \\instrument piano :4 C4 D4 |";

    public static TheoryData<string, string> PresetsAtOneTone => new()
    {
        { "Dive", "0:0 60:-4" },
        { "Dip", "0:0 30:-4 60:0" },
        { "Release (up)", "0:-4 60:0" },
        { "Inverted dip", "0:0 30:4 60:0" },
        { "Return", "0:4 30:4 60:0" },
        { "Release (down)", "0:4 60:0" },
    };

    private static BendGraphPreset PresetNamed(string name) => WhammyTool.Presets.Single(preset => preset.Name == name);

    private static BendGraph NewGraph() => new(WhammySettings.LowestQuarters, WhammySettings.HighestQuarters);

    private static List<(int Offset, int Value)> Parse(string text)
    {
        Assert.True(BendGraph.TryParse(text, out var curve));
        return curve;
    }

    /// <summary>The whammy points of a beat as graph text: offsets rounded (a save reads 20 back as 19.999...) and a point a file repeats on one spot named once.</summary>
    private static string ReadBack(Score score, int beat = 0)
    {
        var points = score.Tracks[GuitarTrack].Staves[0].Bars[0].Voices[0].Beats[beat].WhammyBarPoints ?? [];
        return BendGraph.TextOf(points.Select(point => ((int)Math.Round(point.Offset), (int)Math.Round(point.Value))).Distinct());
    }

    [Fact]
    public void ThePresetList_HasGuitarPro8sSixWhammyPresets_InOrder()
    {
        Assert.Equal(["Dive", "Dip", "Release (up)", "Inverted dip", "Return", "Release (down)"], WhammyTool.Presets.Select(preset => preset.Name));
    }

    [Theory]
    [MemberData(nameof(PresetsAtOneTone))]
    public void EachPreset_MakesItsPoints_AtOneTone(string name, string expected)
    {
        Assert.Equal(expected, BendGraph.TextOf(PresetNamed(name).Points(4)));
    }

    [Theory]
    [InlineData("Dive", 12, "0:0 60:-12")]
    [InlineData("Dip", 6, "0:0 30:-6 60:0")]
    [InlineData("Release (up)", 1, "0:-1 60:0")]
    [InlineData("Return", 2, "0:2 30:2 60:0")]
    public void EachPreset_FollowsTheHeight(string name, int height, string expected)
    {
        Assert.Equal(expected, BendGraph.TextOf(PresetNamed(name).Points(height)));
    }

    [Theory]
    [MemberData(nameof(PresetsAtOneTone))]
    public void EachPreset_FitsTheGraph_AndAFile(string name, string expected)
    {
        var graph = NewGraph();

        graph.Load(PresetNamed(name).Points(4));

        Assert.Equal(expected, graph.ToText());
        Assert.Equal("", WhammyKind.Problem(graph.Points));
    }

    [Fact]
    public void AnUpPresetAtABigHeight_IsKeptToTheGraphsTopLine()
    {
        var graph = NewGraph();

        graph.Load(PresetNamed("Inverted dip").Points(12));

        Assert.Equal("0:0 30:4 60:0", graph.ToText());
    }

    [Theory]
    [InlineData(30, -9.4, 30, -9)]
    [InlineData(30, -14, 30, -12)]
    [InlineData(17.4, -0.4, 15, 0)]
    [InlineData(30, 9, 30, 4)]
    [InlineData(-5, 2.6, 0, 3)]
    public void APoint_SnapsBelowZero_ToTheGridOfThreeTonesDownAndOneUp(double offset, double value, int snappedOffset, int snappedValue)
    {
        Assert.Equal((snappedOffset, snappedValue), NewGraph().Snap(offset, value));
    }

    [Fact]
    public void TheGraphsUnits_PutZeroThreeQuartersUpTheGrid()
    {
        var editor = new BendGraphEditor(NewGraph());

        Assert.Equal((0.5, 0.75), editor.UnitOf((30, 0)));
        Assert.Equal((1.0, 0.0), editor.UnitOf((60, -12)));
        Assert.Equal((0.0, 1.0), editor.UnitOf((0, 4)));
    }

    [Fact]
    public void ADraggedPoint_GoesBelowZero()
    {
        var editor = new BendGraphEditor(NewGraph());
        editor.SetCurve(Parse("0:0 30:-4 60:0"));

        Assert.True(editor.Press(0.5, 0.5, 0.05, 0.05, 0.05));
        editor.Drag(0.5, 0.6875);
        Assert.Equal(-1, editor.Graph.Points[1].Value);

        editor.Drag(0.5, 0.25);
        Assert.Equal("0:0 30:-8 60:0", editor.Graph.ToText());
    }

    [Fact]
    public void APreset_TakesTheFarthestHeightOfTheDrawnCurve_UpOrDown()
    {
        var editor = new BendGraphEditor(NewGraph());
        editor.SetCurve(Parse("0:0 60:-8"));

        editor.LoadPreset(PresetNamed("Dip"));
        Assert.Equal("0:0 30:-8 60:0", editor.Graph.ToText());

        editor.SetCurve(Parse("0:0 60:2"));
        editor.LoadPreset(PresetNamed("Inverted dip"));
        Assert.Equal("0:0 30:2 60:0", editor.Graph.ToText());

        editor.SetCurve(Parse("0:0 60:0"));
        editor.LoadPreset(PresetNamed("Dive"));
        Assert.Equal("0:0 60:-4", editor.Graph.ToText());
    }

    [Theory]
    [InlineData("0:0 10:-3 30:-6 45:-2 60:-5", "0:0 30:-6 60:-5")]
    [InlineData("0:0 15:-4 30:-8 45:-4 60:0", "0:0 30:-8 60:0")]
    [InlineData("0:0 15:-4 30:-4 60:0", "0:0 15:-4 30:-4 60:0")]
    public void ACurveAFileCannotKeep_IsCutByTheGraph(string curve, string expected)
    {
        var graph = NewGraph();

        graph.Load(Parse(curve));

        Assert.Equal(expected, graph.ToText());
        Assert.Equal("", WhammyKind.Problem(graph.Points));
    }

    [Theory]
    [InlineData("0:0 60:0", "flat")]
    [InlineData("0:0 32:-4 60:-4", "in order")]
    [InlineData("0:0 30:-33 60:0", "in order")]
    [InlineData("0:0 30:33 60:0", "in order")]
    [InlineData("0:0 65:-4", "in order")]
    [InlineData("0:0 30:-4 20:-4 60:0", "in order")]
    [InlineData("0:0 10:-4 20:-8 40:-8 60:0", "four points")]
    [InlineData("0:0 10:-4 20:-4 30:-4 40:-4 60:0", "four points")]
    [InlineData("0:0 15:-4 30:-8 60:0", "four points")]
    [InlineData("0:0 30:-2 60:-4", "straight line")]
    [InlineData("0:-4 20:-2 40:-2 60:0", "straight line")]
    public void ACurveAFileWouldLoseOrChange_IsRefusedByTheCommand(string text, string expectedWord)
    {
        var score = TestSongs.FromAlphaTex(Song);

        var result = new WhammyCommand(Beats(GuitarTrack, 0), WhammySettings.ForCurve(Parse(text))).Apply(score);

        Assert.False(result.Success);
        Assert.Contains(expectedWord, result.Message);
        Assert.Equal("", ReadBack(score));
    }

    [Theory]
    [MemberData(nameof(PresetsAtOneTone))]
    public void EachPreset_IsWrittenAsTheBeatsWhammyPoints_ReadBack_KeptBySave_AndUndone(string name, string expected)
    {
        var score = TestSongs.FromAlphaTex(Song);
        var graph = NewGraph();
        graph.Load(PresetNamed(name).Points(4));
        var command = new WhammyCommand(Beats(GuitarTrack, 0), WhammySettings.ForCurve(graph.Points));

        string applied = AssertKeptByASaveAndUndoneByUndo(score, command, result => ReadBack(result));

        Assert.Equal(expected, applied);
        Assert.Equal("", ReadBack(score));
    }

    [Theory]
    [InlineData("0:0 30:-6 60:-2")]
    [InlineData("0:0 20:-8 40:-8 60:0")]
    [InlineData("0:-12 60:4")]
    [InlineData("0:0 5:-1 55:-1 60:0")]
    [InlineData("5:0 60:-4")]
    public void ADrawnCurveAFileCanKeep_IsReadBackExactly_KeptBySave_AndUndone(string curve)
    {
        var score = TestSongs.FromAlphaTex(Song);

        string applied = AssertKeptByASaveAndUndoneByUndo(score, new WhammyCommand(Beats(GuitarTrack, 1), WhammySettings.ForCurve(Parse(curve))), result => ReadBack(result, 1));

        Assert.Equal(curve, applied);
    }

    [Fact]
    public void TheCurve_IsOnTheBeat_SoAChordTakesItOnce_AndTheNotesHaveNoBend()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 (5.6 5.5) 6.6 |");
        var notes = score.Tracks[GuitarTrack].Staves[0].Bars[0].Voices[0].Beats[0].Notes;

        Assert.True(new WhammyCommand([Beat(GuitarTrack, 0, 0)], WhammySettings.ForCurve(Parse("0:0 30:-4 60:0"))).Apply(score).Success);

        Assert.Equal("0:0 30:-4 60:0", ReadBack(score));
        Assert.Equal(2, notes.Count);
        Assert.All(notes, note => Assert.True(note.BendPoints is null or { Count: 0 }));
    }

    [Fact]
    public void ADrawnCurve_IsOneUndoStep_NamedInPlainWords()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var history = new EditHistory(score);

        Assert.True(history.Do(new WhammyCommand(Beats(GuitarTrack, 0, 1), WhammySettings.ForCurve(Parse("0:-4 60:0")))).Success);
        Assert.Equal("Undo Add whammy bar", history.UndoText);
        Assert.Equal("0:-4 60:0", ReadBack(score, 1));

        history.Undo();

        Assert.Equal("", ReadBack(score, 0));
        Assert.Equal("", ReadBack(score, 1));
        Assert.Equal(0, history.UndoSteps);
    }

    [Fact]
    public void ACurveDrawnOverAWhammyBar_ReplacesIt_AndUndoPutsTheOldOneBack()
    {
        var score = TestSongs.FromAlphaTex(Song);
        Assert.True(new WhammyCommand(Beats(GuitarTrack, 0), WhammySettings.Default).Apply(score).Success);
        var command = new WhammyCommand(Beats(GuitarTrack, 0), WhammySettings.ForCurve(Parse("0:0 30:4 60:0")));

        Assert.True(command.Apply(score).Success);
        Assert.Equal("0:0 30:4 60:0", ReadBack(score));

        command.Undo(score);

        Assert.Equal("0:0 60:-4", ReadBack(score));
    }

    [Fact]
    public void ACurveDrawnOnADrumOrKeyboardTrack_IsSkippedAndNamed()
    {
        var score = TestSongs.FromAlphaTex(PianoSong);

        var result = new WhammyCommand([Beat(0, 0, 0)], WhammySettings.ForCurve(Parse("0:0 60:-4"))).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("without strings", result.Message);
    }

    [Fact]
    public void TheDialog_HasTheGraph_OnTheWholeRange_WithGuitarPro8sPresets()
    {
        var fields = EditorTools.Registry.ForId("whammy-bar")!.Fields;
        var curve = fields.Single(field => field.Kind == ToolFieldKind.Curve);

        Assert.Equal((WhammySettings.LowestQuarters, WhammySettings.HighestQuarters), (curve.Min, curve.Max));
        Assert.Equal(WhammyTool.Presets, curve.CurvePresets);
        Assert.Equal("0:0 60:-4", curve.Default);
    }

    [Fact]
    public void ADrawnCurve_RunsFromTheDialog_AsCustomCurve()
    {
        var tool = EditorTools.Registry.ForId("whammy-bar")!;
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));
        screen.Selection.SelectNote(NoteAt(screen.Score, GuitarTrack, 2));
        var values = ToolValues.Defaults(tool.Fields).With("type", WhammyKind.CustomName).With("curve", "0:0 20:-8 40:-8 60:4");

        var result = tool.Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Equal("0:0 20:-8 40:-8 60:4", ReadBack(screen.Score, 2));
        Assert.Equal("", tool.Fields.Single(field => field.Kind == ToolFieldKind.Curve).Check!("0:0 20:-8 40:-8 60:4"));
        Assert.Contains("flat", tool.Fields.Single(field => field.Kind == ToolFieldKind.Curve).Check!("0:0 60:0"));
    }

    [Fact]
    public void TheGraphAndTheTypeAndHeight_FollowEachOther()
    {
        var fields = EditorTools.Registry.ForId("whammy-bar")!.Fields;
        var curve = fields.Single(field => field.Kind == ToolFieldKind.Curve);
        var values = ToolValues.Defaults(fields).With("type", "Dip").With("height", WhammyTool.HeightWords(-8));

        Assert.Equal("0:0 30:-8 60:0", curve.CurveFollowingSettings!(values));
        Assert.Equal([("type", "Dip"), ("height", "Down 2 tones")], curve.SettingsFollowingCurve!("0:0 30:-8 60:0"));
        Assert.Equal([("type", "Rise"), ("height", "Up 1 tone")], curve.SettingsFollowingCurve!("0:4 60:0"));
        Assert.Equal([("type", WhammyKind.CustomName)], curve.SettingsFollowingCurve!("0:0 20:-8 40:-8 60:4"));
        Assert.Null(curve.CurveFollowingSettings!(values.With("type", "Continue")));
        Assert.Null(curve.CurveFollowingSettings!(values.With("type", WhammyKind.CustomName)));
    }

    [Fact]
    public void TheDialog_OpensOnTheWhammyBarOfTheSelectedBeat()
    {
        var tool = EditorTools.Registry.ForId("whammy-bar")!;
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));
        screen.Selection.SelectNote(NoteAt(screen.Score, GuitarTrack, 1));
        Assert.Empty(tool.StartWith!(screen));
        Assert.True(new WhammyCommand(Beats(GuitarTrack, 1), WhammySettings.ForCurve(Parse("0:0 20:-8 40:-8 60:4"))).Apply(screen.Score).Success);

        var start = tool.StartWith!(screen);

        Assert.Contains(("curve", "0:0 20:-8 40:-8 60:4"), start);
        Assert.Contains(("type", WhammyKind.CustomName), start);
    }


    /// <summary>A whole note with this whammy move, one "offset value" pair (0 to 60, quarter tones) per point, saved as .gp and opened again.</summary>
    private static List<(double Offset, double Value)> Reopened(string points)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :1 3.3 |");
        var beat = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        beat.WhammyBarType = WhammyType.Custom;
        foreach (string point in points.Split(';'))
        {
            var numbers = point.Split(' ').Select(number => double.Parse(number, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            beat.AddWhammyBarPoint(new BendPoint(numbers[0], numbers[1]));
        }

        var saved = TestSongs.RoundTrip(score).Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        return [.. saved.WhammyBarPoints!.Select(point => (point.Offset, point.Value))];
    }

    [Theory]
    [InlineData("0 0;60 -1")]
    [InlineData("0 -1;60 0")]
    [InlineData("0 0;60 1")]
    [InlineData("0 -1;30 -1.5;60 -2")]
    public void ASlowMoveOfAQuarterTone_OpensAsTwoPoints(string points)
    {
        var saved = Reopened(points);

        Assert.Equal(2, saved.Count);
        Assert.Equal(0, saved[0].Offset);
        Assert.Equal(60, saved[1].Offset);
        Assert.Equal(1, Math.Abs(saved[1].Value - saved[0].Value));
    }

    [Theory]
    [InlineData("0 0;15 -1;60 -1", 15, -1)]
    [InlineData("0 0;30 -4;60 0", 30, -4)]
    public void ACornerOrALargeDip_IsReadBackAsBefore(string points, int offset, int value)
    {
        Assert.Contains(((double)offset, (double)value), Reopened(points));
    }
}
