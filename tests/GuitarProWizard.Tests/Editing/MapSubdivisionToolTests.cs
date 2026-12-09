using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class MapSubdivisionToolTests
{
    private const string OneBar = "\\title \"T\" . \\track \"A\" :4 1.6 2.6 3.6 4.6 |";

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(OneBar), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.MapSubdivision)!;

    [Fact]
    public void MapSubdivision_DialogDefaultsAreGood_AndThePreviewSaysWhatOkDoes()
    {
        var screen = Open();
        var defaults = ToolValues.Defaults(Tool().Fields);
        Assert.All(Tool().Fields, field => Assert.Equal("", field.Problem(field.Default)));

        Assert.Equal("Each selected note keeps its pitch and start and becomes one 1/16 note; the rest of its length becomes 1/16 rests.", Tool().Preview!(screen, defaults));
    }

    [Fact]
    public void MapSubdivision_OkMapsEveryNoteToTheChosenGrid()
    {
        var screen = Open();

        Assert.True(Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("grid", "1/8")).Success);

        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(8, beats.Count);
        Assert.Equal([1d, 2d, 3d, 4d], beats.Where(beat => beat.Notes.Count > 0).Select(beat => beat.Notes[0].Fret));
        Assert.All(beats, beat => Assert.Equal(8, (int)beat.Duration));
    }

    [Fact]
    public void MapSubdivision_IsInTheToolsMenuAndTheRightClickWithCtrlShiftF5_OkRunsAsOneUndoStep_AndCancelChangesNothing()
    {
        using var folder = new TempFolder("mapsubdivisiontool");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Items.Single(item => item.Label == "Map to Subdivision...");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == QuantizeTool.Group).Children!.Single(item => item.Label == "Map to Subdivision...");

        Assert.Equal("Ctrl+Shift+F5", barLine.KeyText);
        Assert.Equal("Ctrl+Shift+F5", line.Shortcut);
        Assert.Equal(EditorAction.MapSubdivision, EditorKeys.Find("F5", true, true)!.Action);

        var before = EditTestHelper.SavedContent(screen.Score);
        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.NotEqual(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }
}
