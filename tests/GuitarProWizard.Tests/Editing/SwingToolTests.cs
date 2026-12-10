using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class SwingToolTests
{
    private const string Eighths = "\\title \"T\" . \\track \"A\" :8 0.6 2.6 3.6 5.6 0.6 2.6 3.6 5.6 |";

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Eighths), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.Swing)!;

    [Fact]
    public void Swing_DialogDefaultsAreGood_AndThePreviewSaysWhatOkDoes()
    {
        var screen = Open();
        var defaults = ToolValues.Defaults(Tool().Fields);
        Assert.All(Tool().Fields, field => Assert.Equal("", field.Problem(field.Default)));

        Assert.Equal("The off-beat eighths of 8 selected notes start later (66 percent).", Tool().Preview!(screen, defaults));
        Assert.Equal("The off-beat sixteenths of 8 selected notes start later (75 percent).", Tool().Preview!(screen, defaults.With("unit", "Sixteenth notes").With("amount", "75")));
        Assert.Equal("Nothing changes: 50 percent is straight.", Tool().Preview!(screen, defaults.With("amount", "50")));
    }

    [Fact]
    public void Swing_IsInTheToolsMenuAndTheRightClickWithCtrlShift1_OkRunsAsOneUndoStep_AndCancelChangesNothing()
    {
        using var folder = new TempFolder("swingtool");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Apply Swing...");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == QuantizeTool.Group).Children!.Single(item => item.Label == "Apply Swing...");

        Assert.Equal("Ctrl+Shift+1", barLine.KeyText);
        Assert.Equal("Ctrl+Shift+1", line.Shortcut);
        Assert.Equal(EditorAction.Swing, EditorKeys.Find("D1", true, true)!.Action);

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
