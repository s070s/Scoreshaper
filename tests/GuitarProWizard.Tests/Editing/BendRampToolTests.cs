using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class BendRampToolTests
{
    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(VelocityTestSong.Tex), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.BendRamp)!;

    private static List<int> Peaks(EditorScreen screen) =>
        [.. ScoreFacts.AllNotes(screen.Score).Take(4).Select(note => NotePerformances.Get(note)?.Wheel.MaxBy(point => Math.Abs(point.Value))?.Value ?? 0)];

    [Fact]
    public void Dialog_EveryDefaultIsGood_AndOkRunsTheRampFromTheSettingsAsOneUndoStep()
    {
        var screen = Open();
        Assert.All(Tool().Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var values = ToolValues.Defaults(Tool().Fields).With("end", "300").With("curve", "Fast start");

        Assert.Equal("4 notes go up from 0 to 300 cents of bend, 100 percent ramp.", Tool().Preview!(screen, values));
        Assert.True(Tool().Run(screen, values).Success);

        Assert.Equal([0, 853, 1365, 1536], Peaks(screen));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal([0, 0, 0, 0], Peaks(screen));
    }

    [Fact]
    public void Tool_IsInThePitchBendMenusWithCtrlShiftF8_OkRunsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("bendrampmenu");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Pitch Bend Ramp...");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == BendTool.Group).Children!.Single(item => item.Label == "Pitch Bend Ramp...");

        Assert.Equal("Ctrl+Shift+F8", barLine.KeyText);
        Assert.Equal(EditorAction.BendRamp, EditorKeys.Find("F8", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+F8", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.Equal([0, 0, 0, 0], Peaks(screen));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal([0, 341, 683, 1024], Peaks(screen));
        Assert.Equal(1, screen.History.UndoSteps);
    }
}
