using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Editing;

public class EditorFileActionsTests
{
    // Answers for the questions, and a list of what was asked.
    private sealed class FakeQuestions(string? name = null, bool confirms = true, bool hasChanges = false) : IFileQuestions
    {
        // A declined "Replace?" brings the name box back: it is cancelled then, or the same question would come for ever.
        private bool declined;

        public List<string> Asked { get; } = [];

        /// <summary>What happens while a question is open.</summary>
        public Action WhileOpen { get; init; } = () => { };

        public string? AskName(string question, string currentName, Func<string, string> check)
        {
            Asked.Add(question);
            WhileOpen();
            return declined ? null : name;
        }

        public bool Confirm(string question, string actionText)
        {
            Asked.Add(question);
            WhileOpen();
            declined = !confirms;
            return confirms;
        }

        public bool OpenSongHasChanges()
        {
            Asked.Add("changes");
            return hasChanges;
        }
    }

    private static string SongFile(TempFolder folder, string name, string text = "song")
    {
        string path = Path.Combine(folder.Path, name);
        File.WriteAllText(path, text);
        return path;
    }

    // The Recycle Bin is faked: the file is deleted and remembered, so a test never touches the real one.
    private static EditorFileActions Actions(FakeQuestions questions, List<string> moved, bool hasRecycleBin = true, bool isDemo = false)
    {
        var files = new SongFiles(path => { moved.Add(path); File.Delete(path); return ""; }, _ => hasRecycleBin, isDemo);
        return new EditorFileActions(questions, files, _ => hasRecycleBin, isDemo);
    }

    [Fact]
    public void Questions_NameTheFileAndSayForGoodOnADriveWithoutARecycleBin()
    {
        string path = Path.Combine("songs", "Test Track 04.gp");

        Assert.StartsWith("Rename Test Track 04.gp?", EditorFileActions.RenameQuestion(path));
        Assert.StartsWith("Move Test Track 04.gp to the Recycle Bin?", EditorFileActions.DeleteQuestion(path, hasBin: true));
        Assert.Contains("for good", EditorFileActions.DeleteQuestion(path, hasBin: false));
        Assert.DoesNotContain("for good", EditorFileActions.ReplaceQuestion(path, hasBin: true));
        Assert.Contains("for good", EditorFileActions.ReplaceQuestion(path, hasBin: false));
        Assert.StartsWith("Replace Test Track 04.gp?", EditorFileActions.ReplaceQuestion(path, hasBin: true));
    }

    [Fact]
    public void Rename_ChangesTheFileAndSaysWhatToDoWithTheLists()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "old.gp");
        var questions = new FakeQuestions(name: "new");

        var outcome = Actions(questions, []).Rename(path, () => "");

        string expected = Path.Combine(folder.Path, "new.gp");
        Assert.Equal((FileOutcomeKind.Renamed, expected, false), (outcome.Kind, outcome.NewPath, outcome.OpenSongAffected));
        Assert.True(File.Exists(expected));
        Assert.False(File.Exists(path));
        Assert.Single(questions.Asked);
        var editor = new EditorSettings();
        RecentSongs.Add(editor, path);
        RecentSongs.SetPinned(editor, path, true);
        EditorFileActions.UpdateLists(editor, path, outcome, folder.Path);
        Assert.Equal([expected], editor.RecentSongs);
        Assert.Equal([expected], editor.PinnedSongs);
    }

    [Fact]
    public void Rename_CancelOrTheSameNameChangesNothing()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "old.gp");

        Assert.Equal(FileOutcomeKind.Unchanged, Actions(new FakeQuestions(name: null), []).Rename(path, () => "").Kind);
        Assert.Equal(FileOutcomeKind.Unchanged, Actions(new FakeQuestions(name: "old"), []).Rename(path, () => "").Kind);
        Assert.Equal(FileOutcomeKind.Unchanged, Actions(new FakeQuestions(name: "old.gp"), []).Rename(path, () => "").Kind);
        Assert.Equal([path], Directory.GetFiles(folder.Path));
    }

    [Fact]
    public void Rename_ToANameInUseAsksToReplaceAndNoChangesNothing()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "a.gp");
        string other = SongFile(folder, "b.gp", "other");
        var moved = new List<string>();
        var declined = new FakeQuestions(name: "b", confirms: false);

        var outcome = Actions(declined, moved).Rename(path, () => "");

        Assert.Equal(FileOutcomeKind.Unchanged, outcome.Kind);
        Assert.Contains(declined.Asked, question => question.StartsWith("Replace b.gp?", StringComparison.Ordinal));
        Assert.Equal("other", File.ReadAllText(other));
        Assert.True(File.Exists(path));
        Assert.Empty(moved);
    }

    [Fact]
    public void Rename_ToANameInUseAndYesSendsTheOldSongToTheRecycleBin()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "a.gp", "mine");
        string other = SongFile(folder, "b.gp", "other");
        var moved = new List<string>();

        var outcome = Actions(new FakeQuestions(name: "b"), moved).Rename(path, () => "");

        Assert.Equal(FileOutcomeKind.Renamed, outcome.Kind);
        Assert.Equal([other], moved);
        Assert.Equal("mine", File.ReadAllText(other));
    }

    [Fact]
    public void Rename_ToANameInUseOnADriveWithoutARecycleBinSaysForGoodAndReplacesOnYes()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "a.gp", "mine");
        string other = SongFile(folder, "b.gp", "other");
        var questions = new FakeQuestions(name: "b");

        var outcome = Actions(questions, [], hasRecycleBin: false).Rename(path, () => "");

        Assert.Equal(FileOutcomeKind.Renamed, outcome.Kind);
        Assert.Contains(questions.Asked, question => question.Contains("for good", StringComparison.Ordinal));
        Assert.Equal("mine", File.ReadAllText(other));
    }

    [Fact]
    public void Rename_OfTheOpenSongKeepsItsChangesSoItDoesNotAskAboutThem()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "a.gp");
        var questions = new FakeQuestions(name: "b", hasChanges: true);

        var renamed = Actions(questions, []).Rename(path, () => path);

        Assert.Equal((FileOutcomeKind.Renamed, true), (renamed.Kind, renamed.OpenSongAffected));
        Assert.True(renamed.OpenSongRenamed);
        Assert.DoesNotContain("changes", questions.Asked);
    }

    [Fact]
    public void Rename_OverTheOpenSong_CancelChangesNothing()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "a.gp");
        string open = SongFile(folder, "b.gp");

        var kept = Actions(new FakeQuestions(name: "b", confirms: false, hasChanges: true), []).Rename(path, () => open);

        Assert.Equal(FileOutcomeKind.Unchanged, kept.Kind);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void Rename_OfAnotherSongOverTheOpenOne_IsNotTheOpenSongRenamed_SoTheEditorReopensIt()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "a.gp");
        string open = SongFile(folder, "b.gp");

        var outcome = Actions(new FakeQuestions(name: "b"), []).Rename(path, () => open);

        Assert.True(outcome.OpenSongAffected);
        Assert.False(outcome.OpenSongRenamed);
    }

    [Fact]
    public void Rename_MovesTheRememberedViewOfTheSongToTheNewName()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "a.gp");
        var outcome = Actions(new FakeQuestions(name: "b"), []).Rename(path, () => path);
        var editor = new EditorSettings();
        RollSongViews.Remember(editor, path, MusicViewKind.Split);

        EditorFileActions.UpdateLists(editor, path, outcome, folder.Path);

        Assert.Equal(MusicViewKind.Split, RollSongViews.ViewOf(editor, outcome.NewPath));
        Assert.Null(RollSongViews.ViewOf(editor, path));
        Assert.Single(editor.SongViews);
    }

    [Fact]
    public void RenameAndDelete_TakeTheSongsKeptEntriesWithIt()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "a.gp");
        var audio = new BackingAudioStore(folder.Path);
        audio.Save(path, @"C:\Music\band.mp3", 1);
        var renamed = Actions(new FakeQuestions(name: "b"), []).Rename(path, () => "");

        EditorFileActions.UpdateLists(new EditorSettings(), path, renamed, folder.Path);

        Assert.Null(audio.Load(path));
        Assert.NotNull(audio.Load(renamed.NewPath));

        var deleted = Actions(new FakeQuestions(), []).Delete(renamed.NewPath, () => "");
        EditorFileActions.UpdateLists(new EditorSettings(), renamed.NewPath, deleted, folder.Path);

        Assert.Null(audio.Load(renamed.NewPath));
    }

    [Fact]
    public void Rename_OverTheOpenSongAffectsTheOpenSongToo()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "a.gp");
        string open = SongFile(folder, "b.gp");

        var outcome = Actions(new FakeQuestions(name: "b"), []).Rename(path, () => open);

        Assert.True(outcome.OpenSongAffected);
    }

    [Fact]
    public void Rename_ABadNameOrALockedFileIsAFailureWithOneSentence()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "a.gp");

        var bad = Actions(new FakeQuestions(name: "a:b"), []).Rename(path, () => "");
        using var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var busy = Actions(new FakeQuestions(name: "c"), []).Rename(path, () => "");

        Assert.Equal(FileOutcomeKind.Failed, bad.Kind);
        Assert.Contains("these characters", bad.Message);
        Assert.Equal(FileOutcomeKind.Failed, busy.Kind);
        Assert.Contains("open in another program", busy.Message);
    }

    [Fact]
    public void Delete_AsksThenMovesTheFileToTheRecycleBin()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "a.gp");
        var moved = new List<string>();
        var questions = new FakeQuestions();

        var outcome = Actions(questions, moved).Delete(path, () => "");

        Assert.Equal((FileOutcomeKind.Deleted, false), (outcome.Kind, outcome.OpenSongAffected));
        Assert.StartsWith("Move a.gp to the Recycle Bin?", questions.Asked[0]);
        Assert.Equal([path], moved);
        var editor = new EditorSettings();
        RecentSongs.Add(editor, path);
        RecentSongs.SetPinned(editor, path, true);
        EditorFileActions.UpdateLists(editor, path, outcome, folder.Path);
        Assert.Empty(editor.RecentSongs);
        Assert.Empty(editor.PinnedSongs);
    }

    [Fact]
    public void Delete_CancelChangesNothing_AndTheOpenSongIsNamedAsAffected()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "a.gp");
        var moved = new List<string>();

        var cancelled = Actions(new FakeQuestions(confirms: false), moved).Delete(path, () => path);
        var opened = Actions(new FakeQuestions(), moved).Delete(path, () => path);

        Assert.Equal(FileOutcomeKind.Unchanged, cancelled.Kind);
        Assert.Equal((FileOutcomeKind.Deleted, true), (opened.Kind, opened.OpenSongAffected));
        Assert.Equal([path], moved);
    }

    [Fact]
    public void Delete_OnADriveWithoutARecycleBinSaysForGoodAndDeletesOnlyOnYes()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "a.gp");
        var moved = new List<string>();
        var no = new FakeQuestions(confirms: false);

        Assert.Equal(FileOutcomeKind.Unchanged, Actions(no, moved, hasRecycleBin: false).Delete(path, () => "").Kind);
        Assert.True(File.Exists(path));
        Assert.Contains("for good", no.Asked[0]);
        Assert.Equal("Delete for good", EditorFileActions.DeleteButtonText(hasBin: false));
        Assert.Equal(FileOutcomeKind.Deleted, Actions(new FakeQuestions(), moved, hasRecycleBin: false).Delete(path, () => "").Kind);
        Assert.False(File.Exists(path));
        Assert.Empty(moved);
    }

    [Fact]
    public void TheDemoAsksNothingAndChangesNothing()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "a.gp");
        var questions = new FakeQuestions(name: "b");
        var actions = Actions(questions, [], isDemo: true);

        Assert.Equal(FileOutcomeKind.Failed, actions.Rename(path, () => "").Kind);
        Assert.Equal(FileOutcomeKind.Failed, actions.Delete(path, () => "").Kind);
        Assert.Empty(questions.Asked);
        Assert.Equal([path], Directory.GetFiles(folder.Path));
    }

    [Fact]
    public void AFileThatIsGoneIsOneSentenceAndAsksNothing()
    {
        using var folder = new TempFolder("actions");
        string path = Path.Combine(folder.Path, "gone.gp");
        var questions = new FakeQuestions(name: "b");

        Assert.Equal(SongFiles.MissingFileMessage, Actions(questions, []).Rename(path, () => "").Message);
        Assert.Equal(SongFiles.MissingFileMessage, Actions(questions, []).Delete(path, () => "").Message);
        Assert.Empty(questions.Asked);
    }

    // A song that was still being read can arrive under a question that was open already (R5-F10-003).
    [Theory]
    [InlineData("a.gp", "b.gp", false)]
    [InlineData("b.gp", "a.gp", true)]
    public void Rename_AsksForTheOpenSongAfterTheQuestion(string openBefore, string openAfter, bool renamesTheOpenSong)
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "a.gp");
        string open = Path.Combine(folder.Path, openBefore);
        var questions = new FakeQuestions(name: "c") { WhileOpen = () => open = Path.Combine(folder.Path, openAfter) };

        var outcome = Actions(questions, []).Rename(path, () => open);

        Assert.Equal(renamesTheOpenSong, outcome.OpenSongRenamed);
        Assert.Equal(renamesTheOpenSong, outcome.OpenSongAffected);
    }

    [Fact]
    public void Delete_AsksForTheOpenSongAfterTheQuestion()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "a.gp");
        string open = "";
        var questions = new FakeQuestions { WhileOpen = () => open = path };

        var outcome = Actions(questions, []).Delete(path, () => open);

        Assert.True(outcome.OpenSongAffected);
    }

    [Fact]
    public void TheApp_ChangesNoFileWhileASongIsRead()
    {
        string files = AppSource.File("ViewModels", "EditorViewModel.Files.cs");
        string change = AppSource.Method(files, "private void ChangeFile(");

        Assert.Contains("if (IsOpening)", change);
        Assert.Contains("Wait until the song is open.", change);
        Assert.Contains("CanChangeFiles && !IsOpening", files);
        Assert.Contains("Model?.CanChangeFilesNow == true", AppSource.File("EditorView.xaml.cs"));
        Assert.Contains("Tag=\"ChangesFile\"", AppSource.File("EditorView.xaml"));
    }
    [Fact]
    public void Delete_OfTheOpenSongWithChanges_AsksOneQuestionThatNamesThem()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "a.gp");
        var moved = new List<string>();
        var no = new FakeQuestions(confirms: false, hasChanges: true);
        var yes = new FakeQuestions(hasChanges: true);

        var kept = Actions(no, moved).Delete(path, () => path);
        Assert.Equal(FileOutcomeKind.Unchanged, kept.Kind);
        Assert.True(File.Exists(path));
        var deleted = Actions(yes, moved).Delete(path, () => path);

        Assert.Equal((FileOutcomeKind.Deleted, true), (deleted.Kind, deleted.OpenSongAffected));
        Assert.Equal(["changes", "Move a.gp to the Recycle Bin?\n\nYou can get it back from there. Your unsaved changes to it are lost." + EditorFiles.FolderSentence(path)], yes.Asked);
    }

    [Fact]
    public void Rename_OverTheOpenSongWithChanges_NamesThemInTheReplaceQuestion()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "a.gp");
        string open = SongFile(folder, "b.gp");
        var questions = new FakeQuestions(name: "b", confirms: false, hasChanges: true);

        Actions(questions, []).Rename(path, () => open);

        string replace = questions.Asked.Last(question => question.StartsWith("Replace ", StringComparison.Ordinal));
        Assert.EndsWith("so you can get it back from there. Your unsaved changes to it are lost.", replace);
    }

    [Fact]
    public void Delete_OfAnotherSong_AsksNothingAboutChanges()
    {
        using var folder = new TempFolder("actions");
        string path = SongFile(folder, "a.gp");
        var questions = new FakeQuestions(hasChanges: true);

        Actions(questions, []).Delete(path, () => SongFile(folder, "b.gp"));

        Assert.Equal(["Move a.gp to the Recycle Bin?\n\nYou can get it back from there." + EditorFiles.FolderSentence(path)], questions.Asked);
    }

    [Theory]
    [InlineData("riff.gp", "Riff.gp", true)]
    [InlineData("plain.gp", "Riff.gp", false)]
    public void ARememberedView_SurvivesAChangeOfCapitals_AndAReplacedSongsViewGoes(string oldName, string newName, bool hasView)
    {
        var editor = new EditorSettings();
        RollSongViews.Remember(editor, @"C:\s\riff.gp", MusicViewKind.Split);

        RollSongViews.Rename(editor, Path.Combine(@"C:\s", oldName), Path.Combine(@"C:\s", newName));

        Assert.Equal(hasView ? MusicViewKind.Split : null, RollSongViews.ViewOf(editor, Path.Combine(@"C:\s", newName)));
        Assert.Equal(hasView ? 1 : 0, editor.SongViews.Count);
        Assert.DoesNotContain(editor.SongViews, entry => Path.GetFileName(entry.Path) != newName);
    }

}
