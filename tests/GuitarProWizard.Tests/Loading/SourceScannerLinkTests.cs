using System.Diagnostics;
using System.Runtime.InteropServices;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Watching;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Folders reached through links: every real folder is read once and the save folder never, however its path is written.</summary>
public sealed class SourceScannerLinkTests : IDisposable
{
    private const uint RemoveExactDefinition = 0x2 | 0x4;

    private readonly TempFolder temp = new("scanlinks");
    private readonly List<string> links = [];

    public void Dispose()
    {
        // Each link goes by itself first, so that deleting the folder can never follow one.
        foreach (string link in links)
        {
            Directory.Delete(link);
        }

        temp.Dispose();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool DefineDosDevice(uint flags, string drive, string target);

    private string Folder(string name) => Directory.CreateDirectory(Path.Combine(temp.Path, name)).FullName;

    private static string Song(string folder, string name = "A.gp")
    {
        string path = Path.Combine(folder, name);
        File.WriteAllText(path, "the same song");
        return path;
    }

    // A junction needs no administrator rights; .NET can only make symbolic links, which do.
    private string Link(string name, string target)
    {
        string link = Path.Combine(temp.Path, name);
        var start = new ProcessStartInfo("cmd.exe") { CreateNoWindow = true, UseShellExecute = false };
        foreach (string argument in (string[])["/c", "mklink", "/J", link, target])
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
        links.Add(link);
        return link;
    }

    private List<string> Scan(string songsFolder, string? saveFolder = null) =>
        SourceScanner.Scan(new InputSettings { InputFolder = songsFolder }, saveFolder ?? Path.Combine(temp.Path, "out"));

    [Fact]
    public void ALinkToAFolderAndOneToAFolderAroundIt_GiveTheSongOnce()
    {
        string tabs = Folder("tabs");
        string guitar = Folder(@"tabs\Guitar");
        Song(guitar);
        string songs = Folder("songs");
        Link(@"songs\Guitar", guitar);
        Link(@"songs\Tabs", tabs);

        Assert.Single(Scan(songs));
    }

    [Fact]
    public void ALinkToTheFolderAroundTheSongsFolder_GivesTheSongOnce()
    {
        string music = Folder("music");
        string songs = Folder(@"music\Songs");
        Song(songs);
        Link(@"music\Songs\Up", music);

        Assert.Single(Scan(songs));
    }

    [Fact]
    public void ASongsFolderThatIsALink_WithALinkToItsOwnFolder_GivesTheSongOnce()
    {
        string songs = Folder("songs");
        string below = Folder(@"songs\below");
        Song(below);
        Link(@"songs\again", below);
        string linkedSongs = Link("linked", songs);

        Assert.Single(Scan(linkedSongs));
    }

    [Fact]
    public void ASaveFolderReachedThroughALink_IsNotRead()
    {
        string songs = Folder("songs");
        string song = Song(songs);
        Song(Folder(@"songs\out"), "Made.gp");
        string saveFolder = Link("save", Path.Combine(songs, "out"));

        Assert.Equal([song], Scan(songs, saveFolder));
    }

    [Fact]
    public void AFolderThatCannotBeOpened_IsNamedInTheCount()
    {
        string songs = Folder("songs");
        Song(songs);
        string gone = Folder("gone");
        // A link whose folder is deleted is still listed as a folder, but cannot be opened.
        Link(@"songs\broken", gone);
        Directory.Delete(gone);
        var unreadable = new List<string>();

        var files = SourceScanner.Scan(new InputSettings { InputFolder = songs }, Path.Combine(temp.Path, "out"), unreadable);

        Assert.Single(files);
        Assert.Single(unreadable);
        Assert.Equal("1 song found; 1 folder could not be opened", NoSongsNotice.WithUnopenedFolders("1 song found", unreadable.Count));
        Assert.Equal("1,150 songs found", NoSongsNotice.WithUnopenedFolders("1,150 songs found", 0));
        Assert.Equal("This folder could not be opened", NoSongsNotice.FolderNotOpened);
    }

    [Fact]
    public void ASongsFolderAtTheTopOfADrive_IsRead()
    {
        string songs = Folder("drive");
        Song(songs);
        var used = DriveInfo.GetDrives().Select(drive => drive.Name[0]).ToList();
        string drive = $"{"ZYXWVUTSRQ".First(letter => !used.Contains(letter))}:";
        Assert.True(DefineDosDevice(0, drive, songs));
        try
        {
            Assert.Equal([$@"{drive}\A.gp"], Scan($@"{drive}\"));
        }
        finally
        {
            DefineDosDevice(RemoveExactDefinition, drive, songs);
        }
    }

    [Fact]
    public void OneFileUnderTwoNames_IsNoCopyOfItself()
    {
        string songs = Folder("songs");
        string song = Song(songs);
        string otherName = Path.Combine(Link("alias", songs), "A.gp");
        string realCopy = Song(songs, "A copy.gp");

        Assert.Empty(ExactCopies.Find([otherName, song]));
        Assert.Equal([realCopy], ExactCopies.Find([otherName, song, realCopy]).Keys);
    }

    [Fact]
    public void ASaveFolderThatIsTheSongsFolderUnderAnotherName_IsRefused()
    {
        string songs = Folder("songs");
        var settings = new WizardSettings();
        settings.Input.InputFolder = songs;
        settings.Output.OutputFolder = Link("alias", songs);

        var problems = SettingsValidator.Validate(settings);

        Assert.Contains(problems, problem => problem.Field == "Output.OutputFolder");
        Assert.NotEmpty(OutputCleaner.Plan(settings.Output.OutputFolder, songs).Problem);
    }

    [Fact]
    public void TheWatcher_SkipsASaveFolderReachedThroughALink()
    {
        string songs = Folder("songs");
        string made = Song(Folder(@"songs\out"), "Made.gp");
        string saveFolder = Link("save", Path.Combine(songs, "out"));
        using var watcher = new FolderWatcher(new InputSettings { InputFolder = songs }, saveFolder, _ => { });

        Assert.False(watcher.IsSongFile(made));
    }
}
