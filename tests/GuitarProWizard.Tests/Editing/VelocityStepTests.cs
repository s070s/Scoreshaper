using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Editing;

/// <summary>SS-ISS-VELOCITY-STEP: Increase velocity and Decrease velocity step the selected notes by the Settings page's step (kept to 1-127), Velocity by opens the Change velocity window; all in the score and the piano roll.</summary>
public sealed class VelocityStepTests
{
    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(VelocityTestSong.Make(), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool(EditorAction action) => EditorTools.Registry.ForAction(action)!;

    private static EditResult Run(EditorScreen screen, EditorAction action) => Tool(action).Run(screen, ToolValues.Defaults(Tool(action).Fields));

    [Fact]
    public void Increase_AddsTheDefaultStepOfTen_AsOneUndoStep()
    {
        var screen = Open();

        Assert.True(Run(screen, EditorAction.IncreaseVelocity).Success);

        Assert.Equal([30, 74, 110, 127], VelocityTestSong.Velocities(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(VelocityTestSong.Start, VelocityTestSong.Velocities(screen.Score));
    }

    [Fact]
    public void Decrease_TakesTheDefaultStepOfTen()
    {
        var screen = Open();

        Assert.True(Run(screen, EditorAction.DecreaseVelocity).Success);

        Assert.Equal([10, 54, 90, 110], VelocityTestSong.Velocities(screen.Score));
    }

    [Fact]
    public void TheStepOfTheSettingIsUsed_AndTheLimitsAre1And127()
    {
        var screen = Open();
        screen.VelocityStep = () => 30;

        Assert.True(Run(screen, EditorAction.DecreaseVelocity).Success);
        Assert.Equal([1, 34, 70, 90], VelocityTestSong.Velocities(screen.Score));
        Assert.True(Run(screen, EditorAction.IncreaseVelocity).Success);
        Assert.True(Run(screen, EditorAction.IncreaseVelocity).Success);
        Assert.Equal([61, 94, 127, 127], VelocityTestSong.Velocities(screen.Score));

        screen.VelocityStep = () => 5;
        Assert.True(Run(screen, EditorAction.DecreaseVelocity).Success);
        Assert.Equal([56, 89, 122, 122], VelocityTestSong.Velocities(screen.Score));
    }

    [Fact]
    public void AllNotesAtALimit_SaysNothingChanges()
    {
        var screen = Open();
        screen.VelocityStep = () => 126;
        Assert.True(Run(screen, EditorAction.IncreaseVelocity).Success);

        var result = Run(screen, EditorAction.IncreaseVelocity);

        Assert.False(result.Success);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void WithNothingSelected_ItIsRefused()
    {
        var screen = Open();
        screen.Selection.Clear();

        Assert.False(Run(screen, EditorAction.IncreaseVelocity).Success);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void InThePianoRoll_TheSameActionsStepTheRollsSelectedNotes_AndAreInItsNoteMenu()
    {
        var screen = Open();
        screen.Selection.Clear();
        var notes = ScoreFacts.AllNotes(screen.Score).Take(4).ToList();
        screen.Selection.SelectNotes(notes.Skip(1).Take(2));

        Assert.True(Run(screen, EditorAction.IncreaseVelocity).Success);

        Assert.Equal([20, 74, 110, 120], VelocityTestSong.Velocities(screen.Score));
        Assert.Contains(EditorAction.IncreaseVelocity, RollNoteTools.NoteMenuActions);
        Assert.Contains(EditorAction.DecreaseVelocity, RollNoteTools.NoteMenuActions);
        Assert.Contains(EditorAction.VelocityBy, RollNoteTools.NoteMenuActions);
    }

    [Fact]
    public void VelocityBy_OpensTheSameWindowAsChangeVelocity_AndChangesByTheTypedAmount()
    {
        var screen = Open();
        var by = Tool(EditorAction.VelocityBy);

        Assert.Same(Tool(EditorAction.ChangeVelocity).Fields, by.Fields);
        Assert.True(by.Run(screen, ToolValues.Defaults(by.Fields).With("points", "-15")).Success);
        Assert.Equal([5, 49, 85, 105], VelocityTestSong.Velocities(screen.Score));
    }

    [Fact]
    public void TheKeysAreShiftUpAndShiftDown_FreeInTheScore_AndNotTheRollsOwn()
    {
        Assert.Equal(EditorAction.IncreaseVelocity, EditorKeys.Find("Up", false, true)!.Action);
        Assert.Equal(EditorAction.DecreaseVelocity, EditorKeys.Find("Down", false, true)!.Action);
        Assert.Equal(EditorAction.PreviousBeat, EditorKeys.Find("Left", false, false)!.Action);
        Assert.Null(EditorKeys.Find("Up", false, true, EditorKeyScope.Roll));
        Assert.Null(EditorKeys.Find("Down", false, true, EditorKeyScope.Roll));
        Assert.True(EditorKeys.IsRunByWindow(EditorAction.IncreaseVelocity));
        Assert.False(EditorKeys.HasKey(EditorTools.Registry.ForAction(EditorAction.VelocityBy)!.Key));
        Assert.Null(EditorKeyOverrides.FindProblem(EditorKeys.Defaults, EditorTools.Registry.ForAction(EditorAction.IncreaseVelocity)!.Key));
    }

    [Fact]
    public void TheStepIsASetting_Default10_KeptInTheFile_AndAnOldFileLoads10()
    {
        using var temp = new TempFolder("velocity-step");
        var settings = new WizardSettings();
        Assert.Equal(10, settings.Editor.VelocityStep);
        settings.Editor.VelocityStep = 25;

        new SettingsStore(temp.Path).SaveLast(settings);

        Assert.Equal(25, new SettingsStore(temp.Path).LoadLast().Editor.VelocityStep);
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{ \"Editor\": { \"PlayLoops\": true } }");
        Assert.Equal(10, new SettingsStore(temp.Path).LoadLast().Editor.VelocityStep);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(126, false)]
    [InlineData(127, true)]
    public void TheStepBox_AcceptsOneTo126(int step, bool isProblem)
    {
        var settings = new WizardSettings();
        settings.Editor.VelocityStep = step;

        var problems = SettingsValidator.Validate(settings, checkFolders: false);

        Assert.Equal(isProblem, problems.Any(problem => problem.Field == "Editor.VelocityStep"));
        Assert.True(PersonalSettings.DoesNotChangeRunOutput("VelocityStep"));
    }
}
