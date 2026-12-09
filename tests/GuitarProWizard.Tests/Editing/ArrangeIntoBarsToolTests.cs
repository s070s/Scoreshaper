using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class ArrangeIntoBarsToolTests
{
    private const string TwoBars = "\\title \"T\" . \\track \"A\" :4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 |";

    /// <summary>Two 4/4 bars whose time signature was changed by hand to 3/4, so the music is in the wrong bars.</summary>
    private static EditorScreen Open()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        score.MasterBars.ToList().ForEach(masterBar => masterBar.TimeSignatureNumerator = 3);
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.ArrangeBars)!;

    [Fact]
    public void Arrange_HasNoSettings_AndOkLaysTheMusicIntoThreeBars()
    {
        var screen = Open();
        Assert.Empty(Tool().Fields);

        Assert.True(Tool().Run(screen, ToolValues.Defaults(Tool().Fields)).Success);

        Assert.Equal(3, screen.Score.MasterBars.Count);
        Assert.Empty(BarRules.FindLengthProblems(screen.Score));
        Assert.Equal([3, 3, 2], screen.Score.Tracks[0].Staves[0].Bars.Select(bar => bar.Voices[0].Beats.Count(beat => beat.Notes.Count > 0)));
    }

    [Fact]
    public void Arrange_IsInTheToolsMenuBarsGroupAndTheRightClickWithShiftF12_AndRunsAsOneUndoStep()
    {
        using var folder = new TempFolder("arrangetool");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Items.Single(item => item.Label == "Arrange into Bars");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == BarTools.Group).Children!.Single(item => item.Label == "Arrange into Bars");

        Assert.Equal("Shift+F12", barLine.KeyText);
        Assert.Equal("Shift+F12", line.Shortcut);
        Assert.Equal(EditorAction.ArrangeBars, EditorKeys.Find("F12", false, true)!.Action);

        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.True(line.Run!().Success);
        Assert.NotEqual(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(2, screen.Score.MasterBars.Count);
    }
}
