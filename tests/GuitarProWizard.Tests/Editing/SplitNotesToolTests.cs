using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class SplitNotesToolTests
{
    private const string OneBar = "\\title \"T\" . \\track \"A\" :4 1.6.1 |";
    private const string CursorChoice = "At the cursor (over another voice)";
    private const string CursorAtTheEdge = "The cursor stands at the edge of the selected notes. Put it on a note of another voice, or choose At every beat.";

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

        Assert.Equal("1 selected note is cut at every beat; the pieces are attacked again.", Tool().Preview!(screen, defaults));
        Assert.Equal(CursorAtTheEdge, Tool().Preview!(screen, defaults.With("place", CursorChoice)));
        // A settings file keeps the key, so a choice used before comes back.
        Assert.Equal(CursorChoice, Tool().Fields.Single(field => field.Key == "place").ShownTextOf("cursor"));
        Assert.Equal("1 selected note is cut at every 1/16; the pieces are tied to each other.",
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
        Assert.True(Tool().Run(Open(), ToolValues.Defaults(Tool().Fields)).Success);
        Assert.Equal(CursorAtTheEdge, Tool().Run(Open(), ToolValues.Defaults(Tool().Fields).With("place", CursorChoice)).Message);
    }

    [Fact]
    public void Split_IsInTheToolsMenuAndTheRightClickWithShiftF11_OkRunsAsOneUndoStep_AndCancelChangesNothing()
    {
        using var folder = new TempFolder("splittool");
        var screen = Open();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("place", "At every beat"));
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);
        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Split notes…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == NoteLength.Group).Children!.Single(item => item.Label == "Split notes…");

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

    private static EditorScreen OpenWithAGraceNoteInVoiceTwo()
    {
        const string song = "\\title \"T\" . :1 1.6 | r.1 | \\voice :4 7.5 7.5.32{gr ob} 7.5.4 7.5.4 7.5.4 |";
        return new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));
    }

    private static Beat PutCursorOnTheNoteBehindTheGrace(EditorScreen screen)
    {
        var beat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[2];
        screen.Cursor.SetVoice(2);
        screen.Cursor.MoveTo(beat, screen.Cursor.Kind, null, null);
        return beat;
    }

    [Fact]
    public void Split_AtTheCursorBehindAGraceNote_CutsAtTheWrittenStart()
    {
        var screen = OpenWithAGraceNoteInVoiceTwo();
        PutCursorOnTheNoteBehindTheGrace(screen);
        screen.Selection.SelectNote(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0]);

        var result = Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("place", CursorChoice));

        Assert.True(result.Success, result.Message);
        var pieces = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(960.0, pieces[0].DisplayDuration);
        Assert.Equal(3840.0, pieces.Sum(beat => beat.DisplayDuration));
    }

    [Fact]
    public void Split_AtTheCursorOnTheSelectedNoteBehindAGraceNote_CutsNothing()
    {
        var screen = OpenWithAGraceNoteInVoiceTwo();
        var beat = PutCursorOnTheNoteBehindTheGrace(screen);
        screen.Selection.SelectNote(beat.Notes[0]);

        var result = Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("place", CursorChoice));

        Assert.False(result.Success);
        Assert.Equal(CursorAtTheEdge, result.Message);
    }
}
