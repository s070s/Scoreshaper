using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class RepeatLastToolTests
{
    private const string TwoBars = "\\title \"T\" . \\track \"A\" :4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 |";
    private const string NoToolYet = "Run a tool first, then it can be repeated.";

    private static readonly EditorMenuState NothingRunYet = new(true, true, true, true, true, true, true, true, true, true);

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoBars), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.RepeatLast)!;

    [Fact]
    public void RepeatLast_IsOffWithATooltipUntilAToolHasRun_AndOnAfterwards()
    {
        var line = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Repeat Last Tool");

        Assert.False(EditorMenuBar.IsEnabled(line, NothingRunYet));
        Assert.Equal(NoToolYet, EditorMenuBar.DisabledTip(line, NothingRunYet));
        Assert.True(EditorMenuBar.IsEnabled(line, NothingRunYet with { HasLastTool = true }));
        Assert.Equal("", EditorMenuBar.DisabledTip(line, NothingRunYet with { HasLastTool = true }));
        Assert.False(EditorMenuBar.IsEnabled(line, NothingRunYet with { HasLastTool = true, HasSelection = false }));
    }

    [Fact]
    public void RepeatLast_RunsTheLastToolAgainWithItsSettingsOnTheNewSelection_AsOneUndoStep()
    {
        using var folder = new TempFolder("repeatlasttool");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("copies", "2"));
        var repeatSelected = EditorTools.Registry.ForAction(EditorAction.RepeatSelected)!;

        Assert.False(runner.Run(Tool(), screen).Success);
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(runner.Run(repeatSelected, screen).Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(3, screen.Score.MasterBars.Count - 1);

        // Bar 4 (the old bar 2, 5 6 7 8) is the new selection; the same two copies go after it.
        screen.Selection.SelectBars(screen.Score, 0, 0, 3, 3);
        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.True(runner.Run(Tool(), screen).Success);

        Assert.Equal(2, screen.History.UndoSteps);
        Assert.Equal([1d, 2d, 3d, 4d, 1d, 2d, 3d, 4d, 1d, 2d, 3d, 4d, 5d, 6d, 7d, 8d, 5d, 6d, 7d, 8d, 5d, 6d, 7d, 8d], ScoreFacts.AllNotes(screen.Score).Select(note => note.Fret));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void RepeatLast_IsInTheToolsMenuRepeatGroupAndTheRightClickWithCtrl6_AndRefusesWithNothingChangedBeforeAnyToolRan()
    {
        using var folder = new TempFolder("repeatlastmenu");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Repeat Last Tool");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == RepeatTool.Group).Children!.Single(item => item.Label == "Repeat Last Tool");

        Assert.Equal("Ctrl+6", barLine.KeyText);
        Assert.Equal("Ctrl+6", line.Shortcut);
        Assert.Equal(EditorAction.RepeatLast, EditorKeys.Find("D6", true, false)!.Action);

        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.False(line.Run!().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);
    }
}
