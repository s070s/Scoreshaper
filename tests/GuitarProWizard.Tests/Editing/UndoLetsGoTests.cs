using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>After Undo or Redo the cursor is at the place of the change: a note clicked somewhere else must not take the next key (SS-QB15-C09-C05).</summary>
[Collection(AlphaTabCollection.Name)]
public class UndoLetsGoTests
{
    private const int ChangedBar = 9;
    private const int ClickedBar = 2;

    private static EditorScreen Open()
    {
        string bars = string.Join(" | ", Enumerable.Repeat(":4 3.6 3.6 3.6 3.6", 12));
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"G\" {bars} |");
        return new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
    }

    private static Beat BeatOf(EditorScreen screen, int bar) => screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0];

    private static EditorKeyActions KeysOf(EditorScreen screen) => new(screen, new EditorToolbar(screen));

    private static void MoveTo(EditorScreen screen, int bar)
    {
        var note = BeatOf(screen, bar).Notes[0];
        screen.Cursor.MoveTo(note.Beat, null, (int)note.String, EditorCursor.SoundOf(note));
    }

    private static void Click(EditorScreen screen, int bar)
    {
        MoveTo(screen, bar);
        screen.Selection.SelectNote(BeatOf(screen, bar).Notes[0]);
    }

    private static void TypeSeven(EditorScreen screen)
    {
        var fretKey = EditorKeys.All.First(row => row.Action == EditorAction.Fret);
        Assert.True(KeysOf(screen).Do(fretKey, "7").Success);
    }

    private static List<int> Frets(EditorScreen screen, int bar) => [.. BeatOf(screen, bar).Notes.Select(note => (int)note.Fret)];

    [Fact]
    public void Undo_LetsGoOfANoteClickedElsewhere_SoDeleteWorksAtTheChange()
    {
        var screen = Open();
        MoveTo(screen, ChangedBar);
        TypeSeven(screen);
        Click(screen, ClickedBar);

        Assert.True(screen.Undo().Success);

        Assert.True(screen.Selection.IsEmpty);
        Assert.True(KeysOf(screen).Do(EditorAction.Delete).Success);
        Assert.Empty(Frets(screen, ChangedBar));
        Assert.Equal([3], Frets(screen, ClickedBar));
    }

    [Fact]
    public void Redo_LetsGoOfANoteClickedElsewhere_AndALaterUndoDoesNotPickItAgain()
    {
        var screen = Open();
        MoveTo(screen, ChangedBar);
        TypeSeven(screen);
        Assert.True(screen.Undo().Success);
        Click(screen, ClickedBar);

        Assert.True(screen.Redo().Success);

        Assert.True(screen.Selection.IsEmpty);
        Assert.True(screen.Undo().Success);
        Assert.True(screen.Selection.IsEmpty);
        Assert.True(KeysOf(screen).Do(EditorAction.Delete).Success);
        Assert.Empty(Frets(screen, ChangedBar));
        Assert.Equal([3], Frets(screen, ClickedBar));
    }

    [Fact]
    public void Undo_OfAChangeToTheClickedNote_KeepsItSelected()
    {
        var screen = Open();
        MoveTo(screen, ChangedBar);
        TypeSeven(screen);
        Click(screen, ChangedBar);

        Assert.True(screen.Undo().Success);

        Assert.Equal(ChangedBar, Assert.Single(screen.Selection.Items).Position.Bar);
    }

    [Fact]
    public void UndoAndRedo_KeepTheNotesTheChangeWorkedOn_EvenWithTheCursorElsewhere()
    {
        var screen = Open();
        screen.Selection.SelectNote(BeatOf(screen, ClickedBar).Notes[0]);
        Assert.True(screen.Apply(new DeleteSelectionCommand(screen.Selection.Items)).Success);

        Assert.True(screen.Undo().Success);

        Assert.Equal(ClickedBar, Assert.Single(screen.Selection.Items).Position.Bar);
        Assert.True(screen.Redo().Success);
        Assert.True(screen.Undo().Success);
        Assert.Equal(ClickedBar, Assert.Single(screen.Selection.Items).Position.Bar);
    }

    [Fact]
    public void Undo_KeepsAPassageOfTwoBars()
    {
        var screen = Open();
        MoveTo(screen, ChangedBar);
        TypeSeven(screen);
        screen.Selection.SelectRange(BeatOf(screen, ClickedBar), BeatOf(screen, ClickedBar + 1));
        var marked = screen.Selection.Items.ToList();

        Assert.True(screen.Undo().Success);

        Assert.Equal(marked, screen.Selection.Items);
    }

    [Fact]
    public void Withdraw_AndAnUndoWithThePianoRoll_KeepTheClickedNote()
    {
        var screen = Open();
        MoveTo(screen, ChangedBar);
        TypeSeven(screen);
        Click(screen, ClickedBar);

        Assert.True(screen.Withdraw(1).Success);

        Assert.Single(screen.Selection.Items);
        screen.ShowsScoreAlone = () => false;
        MoveTo(screen, ChangedBar);
        TypeSeven(screen);
        Click(screen, ClickedBar);
        Assert.True(screen.Undo().Success);
        Assert.Equal(ClickedBar, Assert.Single(screen.Selection.Items).Position.Bar);
    }

    [Fact]
    public void TheWindow_SaysWhetherTheScoreShowsAlone()
    {
        string editor = AppSource.File("ViewModels", "EditorViewModel.cs");

        Assert.Contains("screen.ShowsScoreAlone = () => !ShowsRoll;", editor);
    }
}
