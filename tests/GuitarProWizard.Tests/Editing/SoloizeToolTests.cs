using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class SoloizeToolTests
{
    private const string TwoVoices = "\\title \"T\" . \\track \"A\" :4 r.4 1.6.2 r.4 | 3.6.1 | \\voice 5.5.1 | r.1 |";

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoVoices), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.Soloize)!;

    private static List<int> Frets(EditorScreen screen) => [.. ScoreFacts.AllNotes(screen.Score).Where(note => note.Beat.Voice.Bar.Index == 0).Select(note => (int)note.Fret)];

    [Fact]
    public void Soloize_NamesItsRowsInFull_SoNoSentenceIsBrokenMidWay()
    {
        Assert.Equal(["Note to keep"], Tool().Fields.Select(field => field.Label));
    }

    [Fact]
    public void Soloize_DialogDefaultsAreGood_AndThePreviewSaysWhatOkDoes()
    {
        var screen = Open();
        var defaults = ToolValues.Defaults(Tool().Fields);
        Assert.All(Tool().Fields, field => Assert.Equal("", field.Problem(field.Default)));

        Assert.Equal("1 note goes; where notes sound together the highest note stays.", Tool().Preview!(screen, defaults));
        Assert.Equal("1 note goes; where notes sound together the lowest note stays.", Tool().Preview!(screen, defaults.With("keep", "Lowest note")));
    }

    [Fact]
    public void Soloize_OkKeepsTheChosenNote()
    {
        var highest = Open();
        var lowest = Open();
        var defaults = ToolValues.Defaults(Tool().Fields);

        Assert.True(Tool().Run(highest, defaults).Success);
        Assert.True(Tool().Run(lowest, defaults.With("keep", "Lowest note")).Success);

        Assert.Equal([5], Frets(highest));
        Assert.Equal([1], Frets(lowest));
    }

    [Fact]
    public void Soloize_IsInTheToolsMenuAndTheRightClickWithShiftF7_OkRunsAsOneUndoStep_AndCancelChangesNothing()
    {
        using var folder = new TempFolder("soloizetool");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Soloize...");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == NoteLength.Group).Children!.Single(item => item.Label == "Soloize...");

        Assert.Equal("Shift+F7", barLine.KeyText);
        Assert.Equal("Shift+F7", line.Shortcut);
        Assert.Equal(EditorAction.Soloize, EditorKeys.Find("F7", false, true)!.Action);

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
