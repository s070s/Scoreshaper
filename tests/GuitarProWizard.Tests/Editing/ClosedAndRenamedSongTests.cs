namespace GuitarProWizard.Tests.Editing;

/// <summary>What the window shows of a song follows its saves and renames and goes with it when it closes (SS-QB-C13-C05).</summary>
public class ClosedAndRenamedSongTests
{
    private static string Editor => AppSource.File("ViewModels", "EditorViewModel.cs");

    [Fact]
    public void TheShownName_IsReadAgainAfterAChange_ASave_AndARename()
    {
        Assert.Contains("SongTitle = TitleOf(song);", AppSource.Method(Editor, "private void ShowNamesOf("));
        Assert.Contains("ShowNamesOf(openSong!);", AppSource.Method(Editor, "private void RefreshToolbar("));
        Assert.Contains("ShowNamesOf(openSong);", AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.Files.cs"), "private void MoveOpenSongTo("));
    }

    [Fact]
    public void Close_TakesAwayTheUnsavedDot_UndoAndRedo()
    {
        string close = AppSource.Method(Editor, "private void CloseWithoutAsking(");

        Assert.Contains("HasUnsavedChanges = false;", close);
        Assert.Contains("CanUndo = false;", close);
        Assert.Contains("CanRedo = false;", close);
        Assert.Contains("UndoTip = EditorKeys.WithKey(\"Nothing to undo\", EditorAction.Undo);", close);
        Assert.Contains("RedoTip = EditorKeys.WithKey(\"Nothing to redo\", EditorAction.Redo);", close);
    }

    [Fact]
    public void AnotherSong_ShowsAllItsNotes()
    {
        string setSong = AppSource.Method(AppSource.File("ViewModels", "PianoRollViewModel.cs"), "public void SetSong(");

        Assert.Contains("View.HighlightMarks = RollMark.None;", setSong);
    }
}
