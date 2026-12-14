using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class SplitNotesToolTests
{
    private const string OneBar = "\\title \"T\" . \\track \"A\" :4 1.6.1 |";

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(OneBar), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.SplitNotes)!;

    private static List<bool> IsTied(EditorScreen screen) => [.. ScoreFacts.AllNotes(screen.Score).Select(note => note.IsTieDestination)];

    [Fact]
    public void Split_NamesItsRowsInFull_AndThePiecesAreEitherPlayedAgainOrTied()
    {
        var pieces = Tool().Fields.Single(field => field.Key == "pieces");

        Assert.Equal(["Split at", "Subdivision", "Pieces"], Tool().Fields.Select(field => field.Label));
        Assert.Equal(["Played again", "Tied"], pieces.Choices);
        // A settings file keeps the key, so a saved choice still reads.
        Assert.Equal("Played again", pieces.ShownTextOf("attack"));
    }

    [Fact]
    public void Split_DialogDefaultsAreGood_AndThePreviewSaysWhatOkDoes()
    {
        var screen = Open();
        var defaults = ToolValues.Defaults(Tool().Fields);
        Assert.All(Tool().Fields, field => Assert.Equal("", field.Problem(field.Default)));

        Assert.Equal("The selected notes are cut at the cursor; the pieces are attacked again.", Tool().Preview!(screen, defaults));
        Assert.Equal("The selected notes are cut at every 1/16; the pieces are tied to each other.",
            Tool().Preview!(screen, defaults.With("place", "At every subdivision").With("grid", "1/16").With("pieces", "Tied")));
    }

    [Fact]
    public void Split_OkCutsAtEveryBeat_AttackedAgainOrTied_AndTheCursorChoiceNeedsANoteOverTheCursor()
    {
        var attacked = Open();
        var tied = Open();
        var defaults = ToolValues.Defaults(Tool().Fields).With("place", "At every beat");

        Assert.True(Tool().Run(attacked, defaults).Success);
        Assert.True(Tool().Run(tied, defaults.With("pieces", "Tied")).Success);

        Assert.Equal([false, false, false, false], IsTied(attacked));
        Assert.Equal([false, true, true, true], IsTied(tied));
        Assert.False(Tool().Run(Open(), ToolValues.Defaults(Tool().Fields)).Success);
    }

    [Fact]
    public void Split_IsInTheToolsMenuAndTheRightClickWithShiftF11_OkRunsAsOneUndoStep_AndCancelChangesNothing()
    {
        using var folder = new TempFolder("splittool");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("place", "At every beat"));
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Split Notes...");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == NoteLength.Group).Children!.Single(item => item.Label == "Split Notes...");

        Assert.Equal("Shift+F11", barLine.KeyText);
        Assert.Equal("Shift+F11", line.Shortcut);
        Assert.Equal(EditorAction.SplitNotes, EditorKeys.Find("F11", false, true)!.Action);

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
