using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class QuantizeToolTests
{
    private static EditorScreen OpenWithOffsets()
    {
        var screen = new EditorScreen(new EditorSong(VelocityTestSong.Make(), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.Quantize)!;

    [Fact]
    public void Quantize_LastSwitchSaysItMovesWrittenNotesOntoTheGrid()
    {
        Assert.Equal("Also move written notes onto the grid", Tool().Fields.Single(field => field.Key == "written").Label);
    }

    [Fact]
    public void Quantize_DialogDefaultsAreGood_AndThePreviewSaysWhatOkDoes()
    {
        var screen = OpenWithOffsets();
        var defaults = ToolValues.Defaults(Tool().Fields);
        Assert.All(Tool().Fields, field => Assert.Equal("", field.Problem(field.Default)));

        Assert.Equal("4 notes: starts move 100 percent toward the 1/16 grid.", Tool().Preview!(screen, defaults));
        Assert.Equal("4 notes: starts and ends move 50 percent toward the 1/8 triplet grid.",
            Tool().Preview!(screen, defaults.With("strength", "50").With("grid", "1/8 triplet").With("ends", "true")));
        Assert.Equal("Nothing changes: give the strength more than 0.", Tool().Preview!(screen, defaults.With("strength", "0")));
    }

    [Fact]
    public void Quantize_OkRunsAsOneUndoStep_AndUndoRestoresTheOffsets()
    {
        var screen = OpenWithOffsets();
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(Tool().Run(screen, ToolValues.Defaults(Tool().Fields)).Success);

        Assert.All(ScoreFacts.AllNotes(screen.Score).Take(4), note => Assert.Equal(0, NotePerformances.Get(note)!.OffsetTicks));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Quantize_IsInTheToolsMenuAndTheRightClickWithCtrlShift0_OkRunsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("quantizetool");
        var screen = OpenWithOffsets();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Quantize...");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == QuantizeTool.Group).Children!.Single(item => item.Label == "Quantize...");

        Assert.Equal("Ctrl+Shift+0", barLine.KeyText);
        Assert.Equal("Ctrl+Shift+0", line.Shortcut);
        Assert.Equal(EditorAction.Quantize, EditorKeys.Find("D0", true, true)!.Action);

        var before = EditTestHelper.SavedContent(screen.Score);
        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.NotEqual(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
    }
}
