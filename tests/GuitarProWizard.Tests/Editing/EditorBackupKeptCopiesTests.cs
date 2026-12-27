using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// Copies that a crash left and nobody answered for stay until a save or Discard (SS-QB-C13-B07). Each EditorBackups instance is one window:
/// closing a song there is RemoveOwn, a save and Discard are Remove.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class EditorBackupKeptCopiesTests
{
    private static Score Song() => TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 0.6 | ");

    private static BackupInfo InfoOf(TempFolder folder, string name = "Song.gp") => new(Path.Combine(folder.Path, name), "", name);

    private static EditorBackups Window(TempFolder folder, bool isDemo = false) => new(Path.Combine(folder.Path, "backups"), isDemo);

    private static string[] Copies(TempFolder folder) =>
        [.. Directory.GetFiles(Path.Combine(folder.Path, "backups"), "*.gp").Select(file => Path.GetFileName(file)!).Order(StringComparer.Ordinal)];

    private static EditorBackups Crashed(TempFolder folder, int copies)
    {
        var window = Window(folder);
        for (int copy = 0; copy < copies; copy++)
        {
            Assert.Equal("", window.Write(InfoOf(folder), Song()));
        }

        return window;
    }

    [Fact]
    public void Cancel_ThenOpenAndCloseWithoutAChange_TwiceOver_TheCopyIsStillOffered()
    {
        using var folder = new TempFolder("kept");
        Crashed(folder, 1);
        var left = Copies(folder);

        var next = Window(folder);
        next.RemoveOwn(InfoOf(folder));
        next.RemoveOwn(InfoOf(folder));
        Window(folder).RemoveOwn(InfoOf(folder));

        Assert.Equal(left, Copies(folder));
        Assert.Single(Window(folder).LeftOver());
    }

    [Fact]
    public void Cancel_ThenEditAndCloseWithoutSaving_RemovesThisWindowsCopiesOnly()
    {
        using var folder = new TempFolder("kept");
        Crashed(folder, 1);
        var left = Copies(folder);
        var next = Crashed(folder, 1);

        next.RemoveOwn(InfoOf(folder));

        Assert.Equal(left, Copies(folder));
        Assert.Single(Window(folder).LeftOver());
    }

    [Fact]
    public void Cancel_ThenEditAndSave_RemovesAllCopies()
    {
        using var folder = new TempFolder("kept");
        Crashed(folder, 1);
        var next = Crashed(folder, 1);

        next.RemoveOwn(InfoOf(folder));
        next.RemoveFor(InfoOf(folder).SongPath);

        Assert.Empty(Window(folder).LeftOver());
    }

    [Fact]
    public void MoreThanThreeCopies_NeverPrunesTheOnesThatWaitForAnAnswer()
    {
        using var folder = new TempFolder("kept");
        Crashed(folder, 3);
        var left = Copies(folder);
        var next = Crashed(folder, 5);

        Assert.Equal(left.Length + EditorBackups.KeepPerSong, Copies(folder).Length);
        next.RemoveOwn(InfoOf(folder));

        Assert.Equal(left, Copies(folder));
    }

    [Fact]
    public void ACopyOfASecondRunningWindow_IsNotRemovedByClosingTheSongInTheFirst()
    {
        using var folder = new TempFolder("kept");
        var first = Crashed(folder, 1);
        Crashed(folder, 1);

        first.RemoveOwn(InfoOf(folder));

        Assert.EndsWith(".000002.gp", Assert.Single(Copies(folder)));
    }

    [Fact]
    public void ARestoredCopy_IsThisWindowsOwn_SoClosingTheSongRemovesIt()
    {
        using var folder = new TempFolder("kept");
        Crashed(folder, 2);
        var next = Window(folder);

        next.Claim(Assert.Single(next.LeftOver()));
        next.RemoveOwn(InfoOf(folder));

        Assert.Empty(Window(folder).LeftOver());
    }

    [Fact]
    public void TheDemo_NeverRemovesACopyOfTheFullVersion()
    {
        using var folder = new TempFolder("kept");
        Crashed(folder, 1);
        var demo = Window(folder, isDemo: true);

        demo.Remove(InfoOf(folder));
        demo.RemoveOwn(InfoOf(folder));
        demo.RemoveFor(InfoOf(folder).SongPath);

        Assert.Single(Copies(folder));
    }

    [Theory]
    [InlineData("Other.gp")]
    [InlineData("SONG.gp")]
    public void Rename_OfASongWithAWaitingCopy_OffersItUnderTheNewName(string newName)
    {
        using var folder = new TempFolder("kept");
        Crashed(folder, 1);
        File.WriteAllText(InfoOf(folder).SongPath, "song");

        var outcome = Actions(folder, new Questions(newName[..^3])).Rename(InfoOf(folder).SongPath, () => "");

        Assert.Equal(FileOutcomeKind.Renamed, outcome.Kind);
        var offer = Assert.Single(Window(folder).LeftOver());
        Assert.Equal(newName, offer.Info.Name);
        Assert.Equal(outcome.NewPath, EditorBackups.Restore(offer, folder.Path, folder.Path).Song!.FilePath);
    }

    [Fact]
    public void Rename_OfAnOpenSong_KeepsTheNumbersAndKnowsItsOwnCopies()
    {
        using var folder = new TempFolder("kept");
        Crashed(folder, 1);
        var window = Crashed(folder, 1);

        window.MoveTo(InfoOf(folder).SongPath, InfoOf(folder, "Other.gp").SongPath);
        window.RemoveOwn(InfoOf(folder, "Other.gp"));

        string kept = Assert.Single(Copies(folder));
        Assert.StartsWith("Other-", kept);
        Assert.EndsWith(".000001.gp", kept);
    }

    [Fact]
    public void Rename_OverASongWithAWaitingCopy_DropsThatCopyAndMovesItsOwn()
    {
        using var folder = new TempFolder("kept");
        Crashed(folder, 1);
        var window = Window(folder);
        window.Write(InfoOf(folder, "Other.gp"), Song());
        window.Write(InfoOf(folder, "Other.gp"), Song());
        File.WriteAllText(InfoOf(folder).SongPath, "song");
        File.WriteAllText(InfoOf(folder, "Other.gp").SongPath, "other");
        var questions = new Questions("Other");

        Actions(folder, questions).Rename(InfoOf(folder).SongPath, () => "");

        var offer = Assert.Single(Window(folder).LeftOver());
        Assert.EndsWith(".000001.gp", offer.FilePath);
        Assert.Single(Copies(folder));
        Assert.Contains("ScoreShaper still keeps unsaved changes of this song", Assert.Single(questions.Asked));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DeleteQuestion_SaysThatWaitingChangesGoToo_OnlyWhenACopyWaits(bool isWaiting)
    {
        using var folder = new TempFolder("kept");
        Crashed(folder, isWaiting ? 1 : 0);
        File.WriteAllText(InfoOf(folder).SongPath, "song");
        var questions = new Questions("Song");

        Actions(folder, questions).Delete(InfoOf(folder).SongPath, () => "");

        Assert.Equal(isWaiting, Assert.Single(questions.Asked).Contains("They are deleted for good.", StringComparison.Ordinal));
        Assert.Empty(Window(folder).LeftOver());
    }

    private static EditorFileActions Actions(TempFolder folder, Questions questions)
    {
        var files = new SongFiles(path => { File.Delete(path); return ""; }, _ => true, false);
        return new EditorFileActions(questions, files, _ => true, false, Window(folder));
    }

    private sealed class Questions(string typedName) : IFileQuestions
    {
        public List<string> Asked { get; } = [];

        public string? AskName(string question, string currentName, Func<string, string> check) => typedName;

        public bool Confirm(string question, string actionText)
        {
            Asked.Add(question);
            return true;
        }

        public bool OpenSongHasChanges() => false;
    }

    private static string AppFile(params string[] names)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return File.ReadAllText(Path.Combine([folder.FullName, "src", "GuitarProWizard.App", .. names])).ReplaceLineEndings("\n");
    }

    [Fact]
    public void TheViewModel_RemovesOnlyItsOwnCopiesOnClose_AndClaimsTheRestoredOne()
    {
        string backups = AppFile("ViewModels", "EditorViewModel.Backups.cs");

        Assert.Contains("backups.RemoveOwn(CurrentBackupInfo)", backups);
        Assert.Contains("backups.Claim(backup)", backups);
    }
}
