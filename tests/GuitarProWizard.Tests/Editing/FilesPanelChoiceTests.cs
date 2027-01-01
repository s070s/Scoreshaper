using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The files panel: what it chooses after a rename or delete, what it says while it reads, and how it tells files of one name apart.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class FilesPanelChoiceTests : IDisposable
{
    private readonly TempFolder temp = new("files-panel");

    public void Dispose() => temp.Dispose();

    [Theory]
    [InlineData("a|b|c", "b", "", "c")]
    [InlineData("a|b|c", "c", "", "b")]
    [InlineData("a", "a", "", null)]
    [InlineData("a|b|c", "a", "z", "z")]
    public void AfterADeleteTheNeighbourIsChosen_AfterARenameTheNewName(string group, string changed, string newPath, string? expected)
    {
        Assert.Equal(expected, EditorFiles.ChosenAfterChange(group.Split('|'), changed, newPath));
    }

    [Theory]
    [InlineData(true, false, "No songs found.")]
    [InlineData(false, false, "Reading the folders…")]
    [InlineData(true, true, "")]
    [InlineData(false, true, "")]
    public void ThePanelSaysItReads_UntilTheFoldersWereRead(bool isRead, bool hasSongs, string expected)
    {
        Assert.Equal(expected, EditorFiles.EmptyPanelText(isRead, hasSongs));
    }

    [Fact]
    public void FourteenFilesOfOneName_GetFourteenFolders_AndASingleNameGetsNone()
    {
        var paths = Enumerable.Range(1, 14).Select(number => $@"C:\Made\Track{number}\Song - 01.gp").Append(@"C:\Made\Other.gp").ToList();

        var hints = EditorFiles.FolderHints(paths);

        Assert.Equal(14, hints.Values.Distinct().Count());
        Assert.Equal("Track3", hints[@"C:\Made\Track3\Song - 01.gp"]);
        Assert.DoesNotContain(@"C:\Made\Other.gp", hints.Keys);
    }

    [Fact]
    public void WhenTheFolderNameStandsTwice_TheFolderAboveIsShownToo()
    {
        var hints = EditorFiles.FolderHints([@"C:\Made\Crawling\Bass\a.gp", @"C:\Made\Numb\Bass\a.gp", @"C:\Made\Numb\Drums\a.gp"]);

        Assert.Equal([@"Crawling\Bass", @"Numb\Bass", "Drums"], hints.Values);
    }

    [Fact]
    public void TheQuestionsAboutAFile_NameItsFolder_AndTheRowSaysItAloud()
    {
        string path = @"C:\Songs\Anna\Waltz.gp";

        Assert.EndsWith("It is in the folder Anna.", EditorFileActions.RenameQuestion(path));
        Assert.EndsWith("It is in the folder Anna.", EditorFileActions.DeleteQuestion(path, hasBin: true));
        Assert.EndsWith("It is in the folder Anna.", EditorSaving.SaveOverQuestion(path, @"C:\Songs", @"C:\Made", hasRecycleBin: true));
        Assert.Equal("Waltz.gp, Anna, pinned", FilesRowText.Spoken("Waltz.gp", isPinned: true, "", "Anna"));
    }

    private string SongWithANoteToCheck()
    {
        string path = Path.Combine(temp.Path, "heard.gp");
        var score = TestSongs.FromAlphaTex(":4 3.6 3.6 3.6 3.6 |");
        var mark = new NoteMark(0, 0, 0, 43, 6, Sure: false, HeardAsPitch: 43, AfterBend: false);
        File.WriteAllBytes(path, AudioCheckFile.AddTo(TestSongs.ToGuitarProBytes(score), new AudioCheck(Checked: false, [mark])));
        return path;
    }

    [Fact]
    public void ASongNotReadYet_CountsAsThereWithoutANumber_AndReadingGivesTheNumber()
    {
        string path = SongWithANoteToCheck();
        var known = new KnownSongFiles();

        Assert.Equal(new SongFileFacts(true, 0), known.Know(path));
        known.Replace(KnownSongFiles.ReadAll([path]));

        Assert.Equal(new SongFileFacts(true, 1), known.Know(path));
    }

    [Fact]
    public void AFileThatIsOnlyInTheCloud_IsNotOpenedForItsNumber()
    {
        string path = SongWithANoteToCheck();
        File.SetAttributes(path, FileAttributes.Offline);

        Assert.Equal(new SongFileFacts(true, 0), SongFileFacts.Read(path));
    }

    [Theory]
    [InlineData("EditorViewModel.Files.cs", "var choiceAfter = Files.PlaceOf(path);")]
    [InlineData("EditorViewModel.Files.cs", "_ = Files.RefreshAsync(choiceAfter(outcome.NewPath));")]
    [InlineData("EditorFilesViewModel.cs", "var hints = EditorFiles.FolderHints(paths);")]
    [InlineData("EditorFilesViewModel.cs", "song.FolderHint = nextSong.FolderHint;")]
    [InlineData("EditorViewModel.Compare.cs", "string waiting = SongCompare.WaitingSentence(firstPath, secondPath);")]
    [InlineData("EditorViewModel.Compare.cs", "if (!comparisons.IsLatest(ticket))")]
    [InlineData("EditorViewModel.Compare.cs", "CrashLog.Write(error, \"comparing two songs\");")]
    [InlineData("EditorViewModel.Export.cs", "string tooLong = EditorExport.PathProblem(plan.Select(file => file.Path));")]
    public void TheWindow_UsesTheRules(string file, string call) =>
        Assert.Contains(call, AppSource.File("ViewModels", file), StringComparison.Ordinal);

    [Fact]
    public void TheBendGraph_LetsGoOfItsPoint_WhenTheMouseIsTakenAway()
    {
        string lost = AppSource.Method(AppSource.File("BendGraphControl.cs"), "protected override void OnLostMouseCapture(");

        Assert.Contains("editor.Release();", lost, StringComparison.Ordinal);
    }

    [Fact]
    public void WhileComparing_TheSentenceNamesBothSongs()
    {
        Assert.Equal("Comparing A.gp with B.gp…", SongCompare.WaitingSentence(@"C:\s\A.gp", @"C:\s\B.gp"));
    }
}
