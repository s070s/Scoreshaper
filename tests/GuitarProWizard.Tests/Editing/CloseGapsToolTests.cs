using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class CloseGapsToolTests
{
    private const string OneBar = "\\title \"T\" . \\track \"A\" :4 1.6 r 3.6 4.6 |";

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(OneBar), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.CloseGaps)!;

    private static List<bool> IsNote(EditorScreen screen) => [.. screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat => beat.Notes.Count > 0)];

    [Fact]
    public void CloseGaps_HasNoSettings_AndOkDeletesTheRestAndPullsTheNotesEarlier()
    {
        var screen = Open();
        Assert.Empty(Tool().Fields);

        Assert.True(Tool().Run(screen, ToolValues.Defaults(Tool().Fields)).Success);

        Assert.Equal([true, true, true, false], IsNote(screen));
    }

    [Fact]
    public void CloseGaps_IsInTheToolsMenuAndTheRightClickWithCtrlF12_AndRunsAsOneUndoStep()
    {
        using var folder = new TempFolder("closegapstool");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Close Gaps");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == NoteLength.Group).Children!.Single(item => item.Label == "Close Gaps");

        Assert.Equal("Ctrl+F12", barLine.KeyText);
        Assert.Equal("Ctrl+F12", line.Shortcut);
        Assert.Equal(EditorAction.CloseGaps, EditorKeys.Find("F12", true, false)!.Action);

        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.True(line.Run!().Success);
        Assert.NotEqual(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }
}
