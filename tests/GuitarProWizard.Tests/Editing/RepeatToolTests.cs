using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class RepeatToolTests
{
    private const string TwoBars = "\\title \"T\" . \\track \"A\" :4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 |";

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoBars), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.RepeatSelected)!;

    [Fact]
    public void RepeatSelected_DialogDefaultIsGood_CopiesAreLimitedToOneToSixtyFour_AndThePreviewSaysWhatOkDoes()
    {
        var screen = Open();
        var defaults = ToolValues.Defaults(Tool().Fields);
        var copies = Tool().Fields.Single();

        Assert.Equal("", copies.Problem(copies.Default));
        Assert.Equal("", copies.Problem("64"));
        Assert.NotEqual("", copies.Problem("0"));
        Assert.NotEqual("", copies.Problem("65"));
        Assert.Equal("1 copy of the selection goes straight after it; the music after it in the same tracks moves on.", Tool().Preview!(screen, defaults));
        Assert.Equal("3 copies of the selection go straight after it; the music after it in the same tracks moves on.", Tool().Preview!(screen, defaults.With("copies", "3")));
    }

    [Fact]
    public void RepeatSelected_OkPutsTheCopiesAfterTheSelection()
    {
        var screen = Open();

        Assert.True(Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("copies", "2")).Success);

        Assert.Equal([1d, 2d, 3d, 4d, 1d, 2d, 3d, 4d, 1d, 2d, 3d, 4d, 5d, 6d, 7d, 8d], ScoreFacts.AllNotes(screen.Score).Select(note => note.Fret));
    }

    [Fact]
    public void RepeatSelected_IsInTheToolsMenuRepeatGroupAndTheRightClickWithCtrl5_OkRunsAsOneUndoStep_AndCancelChangesNothing()
    {
        using var folder = new TempFolder("repeattool");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Repeat selected…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == RepeatTool.Group).Children!.Single(item => item.Label == "Repeat selected…");

        Assert.Equal("Ctrl+5", barLine.KeyText);
        Assert.Equal("Ctrl+5", line.Shortcut);
        Assert.Equal(EditorAction.RepeatSelected, EditorKeys.Find("D5", true, false)!.Action);
        Assert.Equal(EditorAction.SetVelocity, EditorKeys.Find("D5", true, true)!.Action);
        Assert.Equal(EditorAction.Fret, EditorKeys.Find("D5", false, false)!.Action);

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
