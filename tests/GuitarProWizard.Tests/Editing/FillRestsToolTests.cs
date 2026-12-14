using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class FillRestsToolTests
{
    private const string ShortBar = "\\title \"T\" . \\track \"A\" :4 1.6 |";

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(ShortBar), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.FillRests)!;

    [Fact]
    public void FillRests_HasNoSettings_AndOkFillsTheBar()
    {
        var screen = Open();
        Assert.Empty(Tool().Fields);

        Assert.True(Tool().Run(screen, ToolValues.Defaults(Tool().Fields)).Success);

        Assert.Equal([4, 4, 2], screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat => (int)beat.Duration));
        Assert.Empty(BarRules.FindLengthProblems(screen.Score));
    }

    [Fact]
    public void FillRests_IsInTheToolsMenuBarsGroupAndTheRightClickWithCtrl4_AndRunsAsOneUndoStep()
    {
        using var folder = new TempFolder("fillreststool");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Fill with rests");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == BarTools.Group).Children!.Single(item => item.Label == "Fill with rests");

        Assert.Equal("Ctrl+4", barLine.KeyText);
        Assert.Equal("Ctrl+4", line.Shortcut);
        Assert.Equal(EditorAction.FillRests, EditorKeys.Find("4", true, false)!.Action);
        Assert.Equal(EditorAction.ChangeVelocity, EditorKeys.Find("4", true, true)!.Action);
        Assert.Equal(EditorAction.Fret, EditorKeys.Find("4", false, false)!.Action);

        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.True(line.Run!().Success);
        Assert.NotEqual(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }
}
