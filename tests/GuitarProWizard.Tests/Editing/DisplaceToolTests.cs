using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class DisplaceToolTests
{
    private const string OneBar = "\\title \"T\" . \\track \"A\" :8 1.6 2.6 3.6 4.6 5.6 6.6 7.6 8.6 |";

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(OneBar), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.Displace)!;

    private static List<double> Frets(EditorScreen screen) => [.. ScoreFacts.AllNotes(screen.Score).Select(note => note.Fret)];

    [Fact]
    public void Displace_DialogDefaultsAreGood_AndThePreviewSaysWhatOkDoes()
    {
        var screen = Open();
        var defaults = ToolValues.Defaults(Tool().Fields);
        Assert.All(Tool().Fields, field => Assert.Equal("", field.Problem(field.Default)));

        Assert.Equal("The selection moves later by 1 x 1/8; what passes the edge comes round on the other side.", Tool().Preview!(screen, defaults));
        Assert.Equal("The selection moves earlier by 3 x 1/16; what passes the edge is cut off.",
            Tool().Preview!(screen, defaults.With("direction", "Earlier").With("steps", "3").With("unit", "1/16").With("edge", "Cut off")));
    }

    [Fact]
    public void Displace_OkMovesLaterOrEarlierByStepsOfTheUnit_AndWrapOrCutAsChosen()
    {
        var later = Open();
        var earlier = Open();
        var cut = Open();
        var defaults = ToolValues.Defaults(Tool().Fields);

        Assert.True(Tool().Run(later, defaults.With("steps", "2")).Success);
        Assert.True(Tool().Run(earlier, defaults.With("direction", "Earlier").With("unit", "1/4")).Success);
        Assert.True(Tool().Run(cut, defaults.With("edge", "Cut off")).Success);

        Assert.Equal([7d, 8d, 1d, 2d, 3d, 4d, 5d, 6d], Frets(later));
        Assert.Equal([3d, 4d, 5d, 6d, 7d, 8d, 1d, 2d], Frets(earlier));
        Assert.Equal([1d, 2d, 3d, 4d, 5d, 6d, 7d], Frets(cut));
    }

    [Fact]
    public void Displace_IsInTheToolsMenuAndTheRightClickWithCtrlShift2_OkRunsAsOneUndoStep_AndCancelChangesNothing()
    {
        using var folder = new TempFolder("displacetool");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Rhythmic displacement...");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == QuantizeTool.Group).Children!.Single(item => item.Label == "Rhythmic displacement...");

        Assert.Equal("Ctrl+Shift+2", barLine.KeyText);
        Assert.Equal("Ctrl+Shift+2", line.Shortcut);
        Assert.Equal(EditorAction.Displace, EditorKeys.Find("D2", true, true)!.Action);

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
