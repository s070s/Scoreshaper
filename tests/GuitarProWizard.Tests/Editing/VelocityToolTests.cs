using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class VelocityToolTests
{
    private static EditorScreen OpenWithVelocities()
    {
        var screen = new EditorScreen(new EditorSong(VelocityTestSong.Make(), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool(EditorAction action) => EditorTools.Registry.ForAction(action)!;

    private static (MenuBarItem BarLine, MenuEntry RightClick) Lines(EditorScreen screen, string label, string folderPath)
    {
        var runner = new ToolRunner(new ToolSettingsStore(folderPath), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Items.Single(item => item.Label == label);
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        return (barLine, tools.Children!.Single(group => group.Label == "Velocity").Children!.Single(item => item.Label == label));
    }

    [Fact]
    public void ChangeVelocity_DialogDefaultsAreGood_AndTheModesRunAsOneUndoStep()
    {
        var screen = OpenWithVelocities();
        var tool = Tool(EditorAction.ChangeVelocity);
        Assert.All(tool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var defaults = ToolValues.Defaults(tool.Fields);

        Assert.Equal("4 notes get 10 points louder.", tool.Preview!(screen, defaults));
        Assert.Equal("4 notes get 30 points softer.", tool.Preview!(screen, defaults.With("amount", "-30")));
        Assert.Equal("4 notes are scaled to 50 percent.", tool.Preview!(screen, defaults.With("mode", "Scale by percent").With("amount", "50")));

        Assert.True(tool.Run(screen, defaults.With("mode", "Scale by percent").With("amount", "50")).Success);
        Assert.Equal([10, 32, 50, 60], VelocityTestSong.Velocities(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(screen.Score));
    }

    [Fact]
    public void ChangeVelocity_IsInTheToolsMenuAndTheRightClickWithCtrlShift4_OkChangesAndCancelChangesNothing()
    {
        using var folder = new TempFolder("velocitytool");
        var screen = OpenWithVelocities();
        var (barLine, line) = Lines(screen, "Change Velocity...", folder.Path);

        Assert.Equal("Ctrl+Shift+4", barLine.KeyText);
        Assert.Equal("Ctrl+Shift+4", line.Shortcut);
        Assert.Equal(EditorAction.ChangeVelocity, EditorKeys.Find("D4", true, true)!.Action);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(EditorAction.ChangeVelocity), screen).Success);
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal([30, 74, 110, 127], VelocityTestSong.Velocities(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
    }
}
