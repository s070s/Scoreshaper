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
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == label);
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
        Assert.Equal("4 notes get 30 points softer.", tool.Preview!(screen, defaults.With("points", "-30")));
        Assert.Equal("4 notes are scaled to 50 percent.", tool.Preview!(screen, defaults.With("mode", "Scale by percent").With("percent", "50")));

        Assert.True(tool.Run(screen, defaults.With("mode", "Scale by percent").With("percent", "50")).Success);
        Assert.Equal([10, 32, 50, 60], VelocityTestSong.Velocities(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(screen.Score));
    }

    [Fact]
    public void PercentRows_AreLabelledTheSameWay_NameThenUnitInBrackets()
    {
        string[] labels = [.. RampVelocityTool.Fields.Concat(BendRampTool.Fields).Concat(CompressVelocityTool.Fields).Concat(TrillTool.Fields).Select(field => field.Label)];

        Assert.Equal(2, labels.Count(label => label == "Influence (percent)"));
        Assert.Contains("Ratio (percent)", labels);
        Assert.Contains("Root note (for scale steps)", labels);
        Assert.DoesNotContain(labels, label => label.EndsWith(" percent", StringComparison.Ordinal));
    }

    [Fact]
    public void ChangeVelocity_HasOneAmountRowForEachMode_EachWithItsOwnRangeAndDefault()
    {
        var fields = Tool(EditorAction.ChangeVelocity).Fields;
        var points = fields.Single(field => field.Key == "points");
        var percent = fields.Single(field => field.Key == "percent");
        var pointsMode = ToolValues.Defaults(fields);
        var percentMode = pointsMode.With("mode", "Scale by percent");

        Assert.Equal(("10", -126, 126), (points.Default, points.Min, points.Max));
        Assert.Equal(("100", 1, 400), (percent.Default, percent.Min, percent.Max));
        Assert.True(points.IsShown(pointsMode));
        Assert.False(percent.IsShown(pointsMode));
        Assert.False(points.IsShown(percentMode));
        Assert.True(percent.IsShown(percentMode));
        Assert.NotEqual("", percent.Problem("-50"));
        Assert.NotEqual("", points.Problem("400"));
        Assert.Equal("4 notes are scaled to 100 percent.", Tool(EditorAction.ChangeVelocity).Preview!(OpenWithVelocities(), percentMode));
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

    [Fact]
    public void SetVelocity_DialogDefaultIsGood_AndTheToolSetsEveryNoteAsOneUndoStep()
    {
        var screen = OpenWithVelocities();
        var tool = Tool(EditorAction.SetVelocity);
        Assert.All(tool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var values = ToolValues.Defaults(tool.Fields).With("velocity", "64");

        Assert.Equal("4 notes get velocity 64.", tool.Preview!(screen, values));
        Assert.True(tool.Run(screen, values).Success);

        Assert.Equal([64, 64, 64, 64], VelocityTestSong.Velocities(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(screen.Score));
    }

    [Fact]
    public void SetVelocity_IsInTheToolsMenuAndTheRightClickWithCtrlShift5_OkSetsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("velocitytool");
        var screen = OpenWithVelocities();
        var (barLine, line) = Lines(screen, "Set Velocity...", folder.Path);

        Assert.Equal("Ctrl+Shift+5", barLine.KeyText);
        Assert.Equal("Ctrl+Shift+5", line.Shortcut);
        Assert.Equal(EditorAction.SetVelocity, EditorKeys.Find("D5", true, true)!.Action);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(EditorAction.SetVelocity), screen).Success);
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(screen.Score));

        Assert.True(line.Run!().Success);
        Assert.Equal([100, 100, 100, 100], VelocityTestSong.Velocities(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void SidePanel_ShowsTheNoteVelocity_AndTypingOneSetsThatNoteOnly()
    {
        var screen = OpenWithVelocities();
        screen.Selection.Clear();
        var panel = new EditorSidePanel(screen, new EditorToolbar(screen));
        screen.Cursor.GoToBar(0);

        Assert.Equal("20", panel.Value(PanelField.Velocity));
        Assert.True(panel.Set(PanelField.Velocity, "77").Success);

        Assert.Equal([77, 64, 100, 120], VelocityTestSong.Velocities(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void VelocityRamp_DialogDefaultsAreGood_AndTheToolRampsTheSelectionAsOneUndoStep()
    {
        var screen = OpenWithVelocities();
        var tool = Tool(EditorAction.RampVelocity);
        Assert.All(tool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var values = ToolValues.Defaults(tool.Fields).With("start", "40").With("end", "100").With("curve", "Fast start");

        Assert.Equal("4 notes go up from 40 to 100, 100 percent ramp.", tool.Preview!(screen, values));
        Assert.True(tool.Run(screen, values).Success);

        Assert.Equal([40, 73, 93, 100], VelocityTestSong.Velocities(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(screen.Score));
    }

    [Fact]
    public void VelocityRamp_IsInTheToolsMenuAndTheRightClickWithCtrlShift6_OkRampsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("velocitytool");
        var screen = OpenWithVelocities();
        var (barLine, line) = Lines(screen, "Velocity Ramp...", folder.Path);

        Assert.Equal("Ctrl+Shift+6", barLine.KeyText);
        Assert.Equal("Ctrl+Shift+6", line.Shortcut);
        Assert.Equal(EditorAction.RampVelocity, EditorKeys.Find("D6", true, true)!.Action);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(EditorAction.RampVelocity), screen).Success);
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(screen.Score));

        Assert.True(line.Run!().Success);
        Assert.Equal([40, 63, 87, 110], VelocityTestSong.Velocities(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void CompressVelocity_DialogDefaultsAreGood_AndBothCentresRunAsOneUndoStep()
    {
        var screen = OpenWithVelocities();
        var tool = Tool(EditorAction.CompressVelocity);
        Assert.All(tool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var average = ToolValues.Defaults(tool.Fields);
        var chosen = average.With("centre", "Chosen velocity").With("ratio", "200");

        Assert.Equal("4 notes are compressed to 50 percent around their average.", tool.Preview!(screen, average));
        Assert.Equal("4 notes are expanded to 200 percent around velocity 64.", tool.Preview!(screen, chosen));

        Assert.True(tool.Run(screen, average).Success);
        Assert.Equal([48, 70, 88, 98], VelocityTestSong.Velocities(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.True(tool.Run(screen, chosen).Success);
        Assert.Equal([1, 64, 127, 127], VelocityTestSong.Velocities(screen.Score));
    }

    [Fact]
    public void CompressVelocity_IsInTheToolsMenuAndTheRightClickWithCtrlShift7_OkRunsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("velocitytool");
        var screen = OpenWithVelocities();
        var (barLine, line) = Lines(screen, "Compress/Expand Velocity...", folder.Path);

        Assert.Equal("Ctrl+Shift+7", barLine.KeyText);
        Assert.Equal("Ctrl+Shift+7", line.Shortcut);
        Assert.Equal(EditorAction.CompressVelocity, EditorKeys.Find("D7", true, true)!.Action);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(EditorAction.CompressVelocity), screen).Success);
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(screen.Score));

        Assert.True(line.Run!().Success);
        Assert.Equal([48, 70, 88, 98], VelocityTestSong.Velocities(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
    }
}
