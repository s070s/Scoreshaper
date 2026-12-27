using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class HumanizeToolTests
{
    private static EditorScreen OpenWithVelocities()
    {
        var screen = new EditorScreen(new EditorSong(VelocityTestSong.Make(), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.Humanize)!;

    [Fact]
    public void Humanize_AndRandomizeSayTheSameThingTheSameWay()
    {
        var randomize = EditorTools.Registry.ForAction(EditorAction.Randomize)!;
        string Label(EditorTool tool, string key) => tool.Fields.Single(field => field.Key == key).Label;
        string Hint(EditorTool tool, string key) => tool.Fields.Single(field => field.Key == key).Explanation ?? "";

        Assert.Equal(Label(randomize, "velocity"), Label(Tool(), "velocity"));
        Assert.Equal("Note starts move by up to (ms)", Label(Tool(), "starts"));
        Assert.Equal("Note ends move by up to (ms)", Label(Tool(), "ends"));
        Assert.Contains("960 ticks = a quarter note", Hint(randomize, "ends"), StringComparison.Ordinal);
        Assert.Contains("100 cents are one semitone", Hint(EditorTools.Registry.ForAction(EditorAction.BendRamp)!, "start"), StringComparison.Ordinal);
        Assert.Contains("100 cents are one semitone", Hint(EditorTools.Registry.ForAction(EditorAction.BendRamp)!, "end"), StringComparison.Ordinal);
        Assert.Equal("8", Tool().Fields.Single(field => field.Key == "velocity").Default);
        Assert.Equal("8", randomize.Fields.Single(field => field.Key == "velocity").Default);
    }

    [Fact]
    public void Humanize_DialogDefaultsAreGood_AndThePreviewSaysWhatHappens()
    {
        var screen = OpenWithVelocities();
        var tool = Tool();
        Assert.All(tool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var defaults = ToolValues.Defaults(tool.Fields);

        Assert.Equal("4 notes move by up to 8 velocity, 8 ms at the start and 10 ms at the end.", tool.Preview!(screen, defaults));
        Assert.Equal("Nothing changes: give velocity, starts or ends an amount.", tool.Preview!(screen, defaults.With("velocity", "0").With("starts", "0").With("ends", "0")));
        screen.Selection.Clear();
        Assert.Equal("Select notes first.", tool.Preview!(screen, defaults));
    }

    [Fact]
    public void Roll_GivesANewSeedThatSuitsTheSeedField_AndOkRunsTheNewRollAsOneUndoStep()
    {
        var screen = OpenWithVelocities();
        var tool = Tool();
        var random = new Random(8);
        var values = ToolValues.Defaults(tool.Fields);
        var seeds = Enumerable.Range(0, 5).Select(_ => HumanizeNotes.RollSeed(random)).ToList();

        Assert.All(seeds, seed => Assert.Equal("", HumanizeNotes.SeedField.Problem(seed.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        Assert.True(seeds.Distinct().Count() > 1);

        Assert.True(tool.Run(screen, values.With(HumanizeNotes.SeedKey, seeds[0].ToString(System.Globalization.CultureInfo.InvariantCulture))).Success);
        var firstRoll = VelocityTestSong.Velocities(screen.Score);
        Assert.True(screen.Undo().Success);
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(screen.Score));

        Assert.True(tool.Run(screen, values.With(HumanizeNotes.SeedKey, seeds[1].ToString(System.Globalization.CultureInfo.InvariantCulture))).Success);
        Assert.NotEqual(firstRoll, VelocityTestSong.Velocities(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(screen.Score));
    }

    [Fact]
    public void Humanize_IsInTheToolsMenuAndTheRightClickWithCtrlShift8_OkRunsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("humanizetool");
        var screen = OpenWithVelocities();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Humanize…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == HumanizeNotes.Group).Children!.Single(item => item.Label == "Humanize…");

        Assert.Equal("Ctrl+Shift+8", barLine.KeyText);
        Assert.Equal("Ctrl+Shift+8", line.Shortcut);
        Assert.Equal(EditorAction.Humanize, EditorKeys.Find("D8", true, true)!.Action);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.NotEqual(VelocityTestSong.Start, VelocityTestSong.Velocities(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
    }
}
