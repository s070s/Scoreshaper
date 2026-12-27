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

        Assert.Equal("The off-beat 1/8 notes of 8 selected notes start later (66%).", Tool().Preview!(screen, defaults));
        Assert.Equal("The off-beat 1/16 notes of 8 selected notes start later (75%).", Tool().Preview!(screen, defaults.With("unit", "1/16").With("amount", "75")));
        Assert.Equal("Nothing changes: 50% is straight.", Tool().Preview!(screen, defaults.With("amount", "50")));
    }

    [Fact]
    public void Swing_AtFiftyOnSwungNotes_SaysThatTheSwingIsTakenAway()
    {
        var screen = Open();
        var fifty = ToolValues.Defaults(Tool().Fields).With("amount", "50");
        Assert.True(screen.Apply(new SwingCommand(screen.Selection.Items, SwingUnit.Eighth, 66)).Success);

        Assert.Equal("The swing of the selected notes is taken away.", Tool().Preview!(screen, fifty));
        // Swung eighths are no swung sixteenths.
        Assert.Equal("Nothing changes: 50% is straight.", Tool().Preview!(screen, fifty.With("unit", "1/16")));
    }

    [Fact]
    public void Swing_IsInTheToolsMenuAndTheRightClickWithCtrlShift1_OkRunsAsOneUndoStep_AndCancelChangesNothing()
    {
        using var folder = new TempFolder("swingtool");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Apply swing…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == QuantizeTool.Group).Children!.Single(item => item.Label == "Apply swing…");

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
