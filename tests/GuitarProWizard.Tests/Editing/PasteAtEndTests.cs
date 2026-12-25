using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Paste with the cursor after the last bar adds the bars it needs, in one undo step.</summary>
public class PasteAtEndTests
{
    private const string TwoBars = "1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 |";

    [Theory]
    [InlineData(1, TwoBars + " 1.6 2.6 3.6 4.6 |")]
    [InlineData(2, TwoBars + " 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 |")]
    public void Paste_WithTheCursorAtTheEnd_AddsTheCopiedBarsAfterTheLast(int copiedBars, string expectedBars)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song(TwoBars)), "", SongPlace.New, [], []));
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));
        var before = EditTestHelper.SavedContent(screen.Score);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, copiedBars - 1);
        Assert.True(keys.Do(EditorAction.Copy).Success);
        screen.Selection.Clear();
        screen.Cursor.LastItem();
        screen.Cursor.NextBeat();
        Assert.True(screen.Cursor.IsAtEnd);

        var result = keys.Do(EditorAction.Paste);

        Assert.True(result.Success, result.Message);
        Assert.Equal(EditTestHelper.NoteFacts(TestSongs.FromAlphaTex(Song(expectedBars))), EditTestHelper.NoteFacts(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal(2 + copiedBars, screen.Score.MasterBars.Count);
    }
}
