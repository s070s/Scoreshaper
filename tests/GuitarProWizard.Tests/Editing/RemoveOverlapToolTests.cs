using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class RemoveOverlapToolTests
{
    private const string OneBar = "\\title \"T\" . \\track \"A\" :4 1.6 r 3.6 4.6 |";
    private const int LongSound = 2880;

    private static EditorScreen Open()
    {
        var score = TestSongs.FromAlphaTex(OneBar);
        NotePerformances.Set(ScoreFacts.AllNotes(score).First(), new NotePerformance(LengthTicks: LongSound));
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.RemoveOverlap)!;

    [Fact]
    public void RemoveOverlap_HasNoSettings_AndOkCutsTheSelectedSounds()
    {
        var screen = Open();
        Assert.Empty(Tool().Fields);

        Assert.True(Tool().Run(screen, ToolValues.Defaults(Tool().Fields)).Success);

        Assert.Equal(1920, NotePerformances.Get(ScoreFacts.AllNotes(screen.Score).First())!.LengthTicks);
    }

    [Fact]
    public void RemoveOverlap_IsInTheToolsMenuAndTheRightClickWithShiftF4_AndRunsAsOneUndoStep()
    {
        using var folder = new TempFolder("removeoverlaptool");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Remove Overlap");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == NoteLength.Group).Children!.Single(item => item.Label == "Remove Overlap");

        Assert.Equal("Shift+F4", barLine.KeyText);
        Assert.Equal("Shift+F4", line.Shortcut);
        Assert.Equal(EditorAction.RemoveOverlap, EditorKeys.Find("F4", false, true)!.Action);

        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.True(line.Run!().Success);
        Assert.NotEqual(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }
}
