using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class ChangeDurationToolTests
{
    private const string OneBar = "\\title \"T\" . \\track \"A\" :4 1.6 2.6 3.6 4.6 |";

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(OneBar), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.ChangeDurations)!;

    private static List<int?> Lengths(EditorScreen screen) => [.. ScoreFacts.AllNotes(screen.Score).Select(note => NotePerformances.Get(note)?.LengthTicks)];

    [Fact]
    public void ChangeDurations_DialogDefaultsAreGood_AndThePreviewSaysWhatOkDoes()
    {
        var screen = Open();
        var defaults = ToolValues.Defaults(Tool().Fields);
        Assert.All(Tool().Fields, field => Assert.Equal("", field.Problem(field.Default)));

        Assert.Equal("4 notes sound 1/8 long, and stop at the next note.", Tool().Preview!(screen, defaults));
        Assert.Equal("4 notes sound 25 percent as long, and may run past the next note.", Tool().Preview!(screen, defaults.With("mode", "Scale by percent").With("percent", "25").With("overlap", "true")));
    }

    [Fact]
    public void ChangeDurations_OkSetsALengthOrScalesByPercent_WithOrWithoutOverlap()
    {
        var lengthScreen = Open();
        var percentScreen = Open();
        var overlapScreen = Open();
        var defaults = ToolValues.Defaults(Tool().Fields);

        Assert.True(Tool().Run(lengthScreen, defaults.With("length", "1/16")).Success);
        Assert.True(Tool().Run(percentScreen, defaults.With("mode", "Scale by percent").With("percent", "50")).Success);
        Assert.True(Tool().Run(overlapScreen, defaults.With("mode", "Scale by percent").With("percent", "200").With("overlap", "true")).Success);

        Assert.Equal([240, 240, 240, 240], Lengths(lengthScreen));
        Assert.Equal([480, 480, 480, 480], Lengths(percentScreen));
        Assert.Equal([1920, 1920, 1920, 1920], Lengths(overlapScreen));
    }

    [Fact]
    public void ChangeDurations_IsInTheToolsMenuAndTheRightClickWithShiftF3_OkRunsAsOneUndoStep_AndCancelChangesNothing()
    {
        using var folder = new TempFolder("changedurationtool");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Items.Single(item => item.Label == "Change Durations...");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == NoteLength.Group).Children!.Single(item => item.Label == "Change Durations...");

        Assert.Equal("Shift+F3", barLine.KeyText);
        Assert.Equal("Shift+F3", line.Shortcut);
        Assert.Equal(EditorAction.ChangeDurations, EditorKeys.Find("F3", false, true)!.Action);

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
