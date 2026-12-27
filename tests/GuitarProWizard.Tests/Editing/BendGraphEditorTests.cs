using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The bend graph's mouse logic and its link to the Bend dialog's settings (SS-ISS-BEND-GRAPH-UI), tested without a window.</summary>
[Collection(AlphaTabCollection.Name)]
public class BendGraphEditorTests
{
    private const string Song = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 |";
    private const double Reach = 0.04;
    private const string TypeKey = "type";
    private const string HeightKey = "height";
    private const string CurveKey = "curve";

    private static BendGraphEditor Editor(string curve = "0:0 30:6 60:0")
    {
        var editor = new BendGraphEditor(new BendGraph());
        editor.SetCurve(BendGraph.TryParse(curve, out var points) ? points : []);
        return editor;
    }

    /// <summary>The place of a spot of the grid on the graph (0 to 1 across, 0 to 1 up).</summary>
    private static (double X, double Y) At(int offset, double quarters) => (offset / 60.0, quarters / 12.0);

    private static ToolField Field(string key) => GuitarBendTool.Fields.Single(field => field.Key == key);

    private static ToolValues Values(string type, string height = "1 tone") => ToolValues.Defaults(GuitarBendTool.Fields).With(TypeKey, type).With(HeightKey, height);

    [Fact]
    public void APressOnAPoint_GrabsIt_AndADragMovesItToTheGrid_OnePointAtATime()
    {
        var editor = Editor();
        int changes = 0;
        editor.Changed += () => changes++;
        var (x, y) = At(30, 6);

        Assert.True(editor.Press(x, y, Reach, Reach, Reach));
        Assert.Equal(1, editor.Grabbed);
        editor.Drag(At(41, 7.6).X, At(41, 7.6).Y);
        editor.Drag(At(42, 7.9).X, At(42, 7.9).Y);
        editor.Release();

        Assert.Equal("0:0 40:8 60:0", editor.Graph.ToText());
        Assert.Equal(1, changes);
        Assert.Equal(-1, editor.Grabbed);
    }

    [Fact]
    public void APressOnTheLine_AddsAPointOnTheGrid_AndGrabsIt()
    {
        var editor = Editor();
        var (x, y) = At(15, 3);

        Assert.True(editor.Press(x + 0.003, y, Reach, Reach, Reach));

        Assert.Equal("0:0 15:6 30:6 60:0", editor.Graph.ToText());
        Assert.Equal(1, editor.Grabbed);
    }

    [Fact]
    public void APressAwayFromTheLineAndThePoints_DoesNothing()
    {
        var editor = Editor();
        int changes = 0;
        editor.Changed += () => changes++;
        var (x, y) = At(15, 11);

        Assert.False(editor.Press(x, y, Reach, Reach, Reach));

        Assert.Equal("0:0 30:6 60:0", editor.Graph.ToText());
        Assert.Equal(0, changes);
    }

    [Fact]
    public void DeletingTheGrabbedPoint_EndsTheDrag_SoTheEndKeepsItsHeight()
    {
        var editor = Editor();
        Assert.True(editor.Press(At(30, 6).X, At(30, 6).Y, Reach, Reach, Reach));

        Assert.True(editor.Delete(At(30, 6).X, At(30, 6).Y, Reach, Reach));
        editor.Drag(At(45, 10).X, At(45, 10).Y);

        Assert.Equal(-1, editor.Grabbed);
        Assert.Equal("0:0 60:0", editor.Graph.ToText());
    }

    [Fact]
    public void ARightPressOnAPoint_DeletesIt_ButNeverTheStartTheEndOrTheLastTwoPoints()
    {
        var editor = Editor("0:0 15:6 30:6 60:0");

        Assert.True(editor.Delete(At(15, 6).X, At(15, 6).Y, Reach, Reach));
        Assert.False(editor.Delete(At(0, 0).X, At(0, 0).Y, Reach, Reach));
        Assert.False(editor.Delete(At(60, 0).X, At(60, 0).Y, Reach, Reach));
        Assert.True(editor.Delete(At(30, 6).X, At(30, 6).Y, Reach, Reach));
        Assert.False(editor.Delete(At(60, 0).X, At(60, 0).Y, Reach, Reach));

        Assert.Equal("0:0 60:0", editor.Graph.ToText());
    }

    [Fact]
    public void ARightPressAwayFromEveryPoint_DeletesNothing()
    {
        var editor = Editor();

        Assert.False(editor.Delete(At(15, 11).X, At(15, 11).Y, Reach, Reach));
        Assert.Equal("0:0 30:6 60:0", editor.Graph.ToText());
    }

    [Fact]
    public void APreset_SetsTheCurveAtTheHeightOfTheOne_AndSaysSo()
    {
        var editor = Editor("0:0 30:8 60:0");
        int changes = 0;
        editor.Changed += () => changes++;

        editor.LoadPreset(BendGraphPreset.All.Single(preset => preset.Name == "Pre-bend"));
        editor.LoadPreset(BendGraphPreset.All.Single(preset => preset.Name == "Pre-bend"));

        Assert.Equal("0:8 60:8", editor.Graph.ToText());
        Assert.Equal(1, changes);
    }

    [Fact]
    public void APresetOnAFlatCurve_UsesTheDefaultHeight()
    {
        var editor = Editor("0:0 60:0");

        editor.LoadPreset(BendGraphPreset.All.Single(preset => preset.Name == "Bend and release"));

        Assert.Equal("0:0 30:4 60:0", editor.Graph.ToText());
    }

    [Fact]
    public void AGraphWithALowerRange_PlacesPointsAndHitsThemByItsOwnRange()
    {
        var editor = new BendGraphEditor(new BendGraph(-8, 4));
        editor.SetCurve([(0, 0), (30, -8), (60, 0)]);

        var (x, y) = editor.UnitOf((30, -8));

        Assert.Equal((0.5, 0.0), (x, y));
        Assert.Equal(1, editor.PointNear(x, y, Reach, Reach));
        Assert.Equal((0.0, 8.0 / 12.0), editor.UnitOf((0, 0)));
    }

    [Theory]
    [InlineData("Bend", "1 tone", "0:0 15:4 60:4")]
    [InlineData("Bend and release", "1 1/2 tones", "0:0 30:6 60:0")]
    [InlineData("Pre-bend", "1/2 tone", "0:2 60:2")]
    [InlineData("Pre-bend and release", "1 tone", "0:4 30:4 60:0")]
    [InlineData("Release", "1 tone", "0:4 60:0")]
    public void TheSettings_DrawTheirCurve_OnTheGraph(string type, string height, string expected)
    {
        Assert.Equal(expected, Field(CurveKey).CurveFollowingSettings!(Values(type, height)));
    }

    [Theory]
    [InlineData("Custom curve")]
    [InlineData("No bend")]
    public void CustomCurveAndNoBend_LeaveTheGraphAsItIs(string type)
    {
        Assert.Null(Field(CurveKey).CurveFollowingSettings!(Values(type)));
    }

    [Theory]
    [InlineData("0:0 15:4 60:4", "Bend", "1 tone")]
    [InlineData("0:0 15:12 60:12", "Bend", "3 tones")]
    [InlineData("0:0 30:6 60:0", "Bend and release", "1 1/2 tones")]
    [InlineData("0:2 60:2", "Pre-bend", "1/2 tone")]
    [InlineData("0:6 30:6 60:0", "Pre-bend and release", "1 1/2 tones")]
    [InlineData("0:4 30:4 60:0", "Pre-bend and release", "1 tone")]
    public void ACurveThatIsAKindAtAListedHeight_ShowsAsThatKindAndHeight(string curve, string type, string height)
    {
        Assert.Equal([(TypeKey, type), (HeightKey, height)], Field(CurveKey).SettingsFollowingCurve!(curve));
    }

    [Theory]
    [InlineData("0:0 15:5 60:5")]
    [InlineData("0:0 10:3 60:5")]
    [InlineData("0:3 60:3")]
    [InlineData("0:0 60:4")]
    [InlineData("0:4 60:0")]
    [InlineData("0:0 20:8 40:8 60:2")]
    public void AnyOtherCurve_ShowsAsCustomCurve_WithTheHeightLeftAlone(string curve)
    {
        Assert.Equal([(TypeKey, "Custom curve")], Field(CurveKey).SettingsFollowingCurve!(curve));
    }

    [Fact]
    public void RunningTheDialog_WithACustomCurve_WritesItAsTheNotesBend_AndUndoPutsItBack()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectNote(NoteAt(score, GuitarTrack, 0));
        var tool = EditorTools.Registry.ForId("guitar-bend")!;
        var values = Values("Custom curve").With(CurveKey, "0:0 10:4 40:4 60:2");

        var result = tool.Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Equal("0:0 10:4 40:4 60:2", BendGraph.TextOf(BendGraph.ReadPoints(NoteAt(score, GuitarTrack, 0))));
        Assert.Equal("", values.Problem(tool.Fields));
    }

    [Fact]
    public void ABadCurveText_IsAProblemOfTheDialog_WhenItShows()
    {
        var tool = EditorTools.Registry.ForId("guitar-bend")!;

        Assert.NotEqual("", Values("Custom curve").With(CurveKey, "0:0 60:0").Problem(tool.Fields));
        Assert.NotEqual("", Values("Bend").With(CurveKey, "nonsense").Problem(tool.Fields));
        Assert.Equal("", Values("No bend").With(CurveKey, "nonsense").Problem(tool.Fields));
    }

    [Fact]
    public void TheDialogOpens_OnTheCurveOfTheSelectedNotesBend()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectNote(NoteAt(score, GuitarTrack, 2));
        Assert.Empty(GuitarBendTool.StartWith(screen));
        var note = NoteAt(score, GuitarTrack, 2);
        note.BendType = AlphaTab.Model.BendType.Custom;
        foreach (var (offset, value) in new[] { (0, 0), (20, 7), (60, 3) })
        {
            note.AddBendPoint(new AlphaTab.Model.BendPoint(offset, value));
        }

        var start = GuitarBendTool.StartWith(screen);

        Assert.Equal([(CurveKey, "0:0 20:7 60:3"), (TypeKey, "Custom curve")], start);
    }

    [Fact]
    public void TheDialogOpens_OnAStandardKindAndHeight_WhenTheNotesBendIsOne()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        Assert.True(new GuitarBendCommand(Beats(GuitarTrack, 1), new GuitarBendSettings(GuitarBendKind.BendAndRelease, 2)).Apply(score).Success);
        screen.Selection.SelectNote(NoteAt(score, GuitarTrack, 1));

        var start = GuitarBendTool.StartWith(screen);

        Assert.Equal([(CurveKey, "0:0 30:2 60:0"), (TypeKey, "Bend and release"), (HeightKey, "1/2 tone")], start);
    }

    [Fact]
    public void TheCurveField_IsTheThirdSetting_AfterTheTypeAndTheHeight()
    {
        Assert.Equal([TypeKey, HeightKey, CurveKey], GuitarBendTool.Fields.Select(field => field.Key));
        Assert.Equal(ToolFieldKind.Curve, Field(CurveKey).Kind);
    }
}
