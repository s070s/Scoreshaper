using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class SongFilesTests
{
    private const string OldText = "old song";

    // The Recycle Bin is faked: the file is deleted and remembered.
    private static SongFiles Files(List<string> moved, bool hasRecycleBin = true, bool isDemo = false) =>
        new(path => { moved.Add(path); File.Delete(path); return ""; }, _ => hasRecycleBin, isDemo);

    private static string SongFile(TempFolder folder, string name, string text = OldText)
    {
        string path = Path.Combine(folder.Path, name);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void Rename_KeepsTheExtensionAndMovesTheContent()
    {
        using var folder = new TempFolder("files");
        string path = SongFile(folder, "old.gp");

        var change = Files([]).Rename(path, "new");

        string expected = Path.Combine(folder.Path, "new.gp");
        Assert.Equal(("", expected), (change.Problem, change.Path));
        Assert.False(File.Exists(path));
        Assert.Equal(OldText, File.ReadAllText(expected));
        Assert.Equal(Path.Combine(folder.Path, "again.gp"), Files([]).Rename(expected, "again.GP").Path);
    }

    [Fact]
    public void Rename_AClashIsRefusedUntilTheMusicianConfirmsThenTheOldOneGoesToTheBin()
    {
        using var folder = new TempFolder("files");
        string path = SongFile(folder, "a.gp");
        string other = SongFile(folder, "b.gp", "other song");
        var moved = new List<string>();
        var files = Files(moved);

        var refused = files.Rename(path, "b");

        Assert.Equal(("A song named b already exists.", path), (refused.Problem, refused.Path));
        Assert.Equal("other song", File.ReadAllText(other));
        Assert.Empty(moved);
        var done = files.Rename(path, "b", new FileAnswers(ReplaceExisting: true));
        Assert.Equal(("", other), (done.Problem, done.Path));
        Assert.Equal([other], moved);
        Assert.Equal(OldText, File.ReadAllText(other));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Rename_OverAnExistingNameOnADriveWithoutARecycleBinNeedsTheForGoodAnswer()
    {
        using var folder = new TempFolder("files");
        string path = SongFile(folder, "a.gp");
        string other = SongFile(folder, "b.gp", "other song");
        var files = Files([], hasRecycleBin: false);

        var refused = files.Rename(path, "b", new FileAnswers(ReplaceExisting: true));

        Assert.Contains("no Recycle Bin", refused.Problem);
        Assert.Equal("other song", File.ReadAllText(other));
        Assert.True(File.Exists(path));
        Assert.Equal("", files.Rename(path, "b", new FileAnswers(ReplaceExisting: true, ConfirmedForGood: true)).Problem);
        Assert.Equal(OldText, File.ReadAllText(other));
    }

    [Theory]
    [InlineData("a:b", "these characters")]
    [InlineData("a/b", "these characters")]
    [InlineData("  ", "Type a name")]
    public void Rename_ABadNameIsOneSentenceAndChangesNothing(string newName, string expected)
    {
        using var folder = new TempFolder("files");
        string path = SongFile(folder, "a.gp");

        var change = Files([]).Rename(path, newName);

        Assert.Contains(expected, change.Problem);
        Assert.Equal(path, change.Path);
        Assert.Equal([path], Directory.GetFiles(folder.Path));
    }

    [Theory]
    [InlineData("CON", "CON")]
    [InlineData("nul.txt", "nul")]
    [InlineData("com1", "com1")]
    [InlineData(" lpt9 ", "lpt9")]
    public void NameProblem_AReservedWindowsNameIsOneSentence(string name, string reserved)
    {
        Assert.Contains($"\"{reserved}\" is a name Windows keeps", SongFiles.NameProblem(name));
        Assert.Equal("", SongFiles.NameProblem("console"));
    }

    [Fact]
    public void Rename_AReservedNameChangesNothing()
    {
        using var folder = new TempFolder("files");
        string path = SongFile(folder, "a.gp");

        var change = Files([]).Rename(path, "aux");

        Assert.Contains("keeps for itself", change.Problem);
        Assert.Equal([path], Directory.GetFiles(folder.Path));
    }

    [Fact]
    public void NewPathFor_KeepsTheFolderAndTheExtensionAndAddsTheEndingOnce()
    {
        string path = Path.Combine(Path.GetTempPath(), "old.mid");
        string expected = Path.Combine(Path.GetTempPath(), "new.mid");

        Assert.Equal(expected, SongFiles.NewPathFor(path, " new "));
        Assert.Equal(expected, SongFiles.NewPathFor(path, "new.MID"));
    }

    [Fact]
    public void Rename_ATooLongPathIsOneSentence()
    {
        using var folder = new TempFolder("files");
        string path = SongFile(folder, "a.gp");

        Assert.Contains("longer than", Files([]).Rename(path, new string('b', 260)).Problem);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void RenameAndDelete_ALockedOrReadOnlyFileIsLeftAlone()
    {
        using var folder = new TempFolder("files");
        string path = SongFile(folder, "a.gp");
        var moved = new List<string>();
        var files = Files(moved);

        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Contains("open in another program", files.Rename(path, "b").Problem);
            Assert.Contains("open in another program", files.Delete(path));
        }

        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            Assert.Contains("read-only", files.Rename(path, "b").Problem);
            Assert.Contains("read-only", files.Delete(path));
            Assert.Equal([path], Directory.GetFiles(folder.Path));
            Assert.Empty(moved);
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    [Fact]
    [SupportedOSPlatform("windows")]
    public void Rename_AFolderThatDeniesNewFilesGivesOneSentenceAndChangesNothing()
    {
        using var folder = new TempFolder("files");
        string path = SongFile(folder, "a.gp");
        var directory = new DirectoryInfo(folder.Path);
        var denyRule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.CreateFiles, AccessControlType.Deny);
        var denied = directory.GetAccessControl();
        denied.AddAccessRule(denyRule);
        directory.SetAccessControl(denied);
        try
        {
            var change = Files([]).Rename(path, "b");

            Assert.Contains("folder is read-only", change.Problem);
            Assert.Equal([path], Directory.GetFiles(folder.Path));
        }
        finally
        {
            var allowed = directory.GetAccessControl();
            allowed.RemoveAccessRule(denyRule);
            directory.SetAccessControl(allowed);
        }
    }

    [Fact]
    public void Delete_MovesTheFileToTheRecycleBin()
    {
        using var folder = new TempFolder("files");
        string path = SongFile(folder, "a.gp");
        var moved = new List<string>();

        Assert.Equal("", Files(moved).Delete(path));

        Assert.Equal([path], moved);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Delete_WithoutARecycleBinNeedsTheForGoodAnswer()
    {
        using var folder = new TempFolder("files");
        string path = SongFile(folder, "a.gp");
        var moved = new List<string>();
        var files = Files(moved, hasRecycleBin: false);

        Assert.Contains("no Recycle Bin", files.Delete(path));
        Assert.True(File.Exists(path));
        Assert.Equal("", files.Delete(path, new FileAnswers(ConfirmedForGood: true)));
        Assert.False(File.Exists(path));
        Assert.Empty(moved);
    }

    [Fact]
    public void Delete_ABinThatFailsLeavesTheFile()
    {
        using var folder = new TempFolder("files");
        string path = SongFile(folder, "a.gp");

        string message = new SongFiles(_ => "Windows said no.", _ => true, false).Delete(path);

        Assert.Contains("Windows said no.", message);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void TheDemoNeverRenamesOrDeletes()
    {
        using var folder = new TempFolder("files");
        string path = SongFile(folder, "a.gp");
        var files = Files([], isDemo: true);

        Assert.Contains("Demo", files.Rename(path, "b").Problem);
        Assert.Contains("Demo", files.Delete(path));
        Assert.Equal([path], Directory.GetFiles(folder.Path));
    }

    [Fact]
    public void ShowInFolder_GivesTheExplorerArgumentsThatSelectTheFile()
    {
        string path = Path.Combine(Path.GetTempPath(), "a song.gp");

        Assert.Equal($"/select,\"{path}\"", SongFiles.ShowInFolder(path));
    }

    [Fact]
    public void Rename_WhenTheLastStepFailsAfterTheOtherSongWentToTheBin_SaysSo()
    {
        using var folder = new TempFolder("files");
        string song = SongFile(folder, "one.gp", "one");
        string other = SongFile(folder, "two.gp", "two");
        string bin = Path.Combine(folder.Path, "bin.gp");
        FileStream? locked = null;
        var files = new SongFiles(path =>
        {
            File.Move(path, bin);
            locked = new FileStream(song, FileMode.Open, FileAccess.Read, FileShare.None);
            return "";
        }, _ => true, isDemo: false);

        var change = files.Rename(song, "two", new FileAnswers(ReplaceExisting: true));
        locked!.Dispose();

        Assert.Contains("Recycle Bin", change.Problem);
        Assert.Equal(song, change.Path);
        Assert.Equal("one", File.ReadAllText(song));
        Assert.Equal("two", File.ReadAllText(bin));
        Assert.False(File.Exists(other));
    }

    [Fact]
    public void Rename_ToANameThatMakesALongPath_CanStillBeSaved()
    {
        using var folder = new TempFolder("files");
        string deep = LongPaths.FolderOfLength(folder.Path, 259 - "\\longer.gp".Length);
        string song = Path.Combine(deep, "a.gp");
        File.WriteAllText(song, "one");
        var moved = new List<string>();

        var change = Files(moved).Rename(song, "longer");

        Assert.Equal("", change.Problem);
        Assert.Equal("", new SongSaver(path => { File.Delete(path); return ""; }, _ => true, isDemo: false)
            .Save(TestSongs.FromBarFrets(1), change.Path));
    }
}
