using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class LengthenIntoGapsToolTests
{
    private const string OneBar = "\\title \"T\" . \\track \"A\" :4 1.6 r 3.6 4.6 |";

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(OneBar), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.LengthenGaps)!;

    private static List<int> Durations(EditorScreen screen) => [.. screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat => (int)beat.Duration)];

    [Fact]
    public void LengthenIntoGaps_HasNoSettings_AndOkFillsTheRestAfterTheNote()
    {
        var screen = Open();
        Assert.Empty(Tool().Fields);

        Assert.True(Tool().Run(screen, ToolValues.Defaults(Tool().Fields)).Success);

        Assert.Equal([2, 4, 4], Durations(screen));
    }

    [Fact]
    public void LengthenIntoGaps_IsInTheToolsMenuAndTheRightClickWithShiftF5_AndRunsAsOneUndoStep()
    {
        using var folder = new TempFolder("lengthengapstool");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Lengthen into gaps");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == NoteLength.Group).Children!.Single(item => item.Label == "Lengthen into gaps");

        Assert.Equal("Shift+F5", barLine.KeyText);
        Assert.Equal("Shift+F5", line.Shortcut);
        Assert.Equal(EditorAction.LengthenGaps, EditorKeys.Find("F5", false, true)!.Action);

        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.True(line.Run!().Success);
        Assert.NotEqual(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }
}
