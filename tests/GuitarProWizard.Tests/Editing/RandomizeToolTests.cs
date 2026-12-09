using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class RandomizeToolTests
{
    private static readonly int[] CMajorClasses = [0, 2, 4, 5, 7, 9, 11];

    private static EditorScreen OpenWithVelocities()
    {
        var screen = new EditorScreen(new EditorSong(VelocityTestSong.Make(), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.Randomize)!;

    [Fact]
    public void Randomize_DialogDefaultsAreGood_AndThePreviewNamesTheChosenProperties()
    {
        var screen = OpenWithVelocities();
        var tool = Tool();
        Assert.All(tool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var defaults = ToolValues.Defaults(tool.Fields);

        Assert.Equal("4 notes get a random velocity.", tool.Preview!(screen, defaults));
        Assert.Equal("4 notes get a random length, velocity, note starts, note ends, pitch.",
            tool.Preview!(screen, defaults.With("lengthOn", "true").With("startsOn", "true").With("endsOn", "true").With("pitchOn", "true")));
        Assert.Equal("Nothing changes: switch a property on.", tool.Preview!(screen, defaults.With("velocityOn", "false")));
    }

    [Fact]
    public void Randomize_OkRunsTheSwitchedOnPropertiesAsOneUndoStep_AndANewRollGivesAnotherResult()
    {
        var screen = OpenWithVelocities();
        var tool = Tool();
        var values = ToolValues.Defaults(tool.Fields).With("lengthOn", "true").With("length", "50").With("velocity", "50");

        Assert.True(tool.Run(screen, values.With(HumanizeNotes.SeedKey, "1")).Success);
        var firstRoll = VelocityTestSong.Velocities(screen.Score);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(screen.Score));

        Assert.True(tool.Run(screen, values.With(HumanizeNotes.SeedKey, "2")).Success);
        Assert.NotEqual(firstRoll, VelocityTestSong.Velocities(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(screen.Score));
    }

    [Fact]
    public void Randomize_PitchInScaleStepsRunsFromTheDialog_AndUndoRestoresThePitches()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 5.3 7.3 5.2 8.2 |"), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var before = EditTestHelper.NoteFacts(screen.Score);
        var values = ToolValues.Defaults(Tool().Fields).With("velocityOn", "false").With("pitchOn", "true").With("pitchUnit", "Scale steps").With("pitch", "3").With("root", "C");

        Assert.True(Tool().Run(screen, values).Success);
        Assert.NotEqual(before, EditTestHelper.NoteFacts(screen.Score));
        Assert.All(ScoreFacts.AllNotes(screen.Score), note => Assert.Contains((int)note.RealValue % 12, CMajorClasses));
        Assert.True(screen.Undo().Success);

        Assert.Equal(before, EditTestHelper.NoteFacts(screen.Score));
    }

    [Fact]
    public void Randomize_IsInTheToolsMenuAndTheRightClickWithCtrlShift9_OkRunsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("randomizetool");
        var screen = OpenWithVelocities();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Items.Single(item => item.Label == "Randomize...");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == HumanizeNotes.Group).Children!.Single(item => item.Label == "Randomize...");

        Assert.Equal("Ctrl+Shift+9", barLine.KeyText);
        Assert.Equal("Ctrl+Shift+9", line.Shortcut);
        Assert.Equal(EditorAction.Randomize, EditorKeys.Find("D9", true, true)!.Action);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.NotEqual(VelocityTestSong.Start, VelocityTestSong.Velocities(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
    }
}
