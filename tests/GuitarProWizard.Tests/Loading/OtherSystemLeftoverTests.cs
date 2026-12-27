using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Watching;

namespace GuitarProWizard.Tests.Loading;

/// <summary>What phones, Macs and Linux leave behind is no song, and a folder whose name ends in a dot stops no other folder from being read.</summary>
public sealed class OtherSystemLeftoverTests : IDisposable
{
    private readonly TempFolder temp = new("leftovers");

    public void Dispose() => temp.Dispose();

    private string Songs => Path.Combine(temp.Path, "songs");

    private string Song(params string[] names)
    {
        string path = Path.Combine([Songs, .. names]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, [1]);
        return path;
    }

    private List<string> Scan(List<string>? unreadable = null, SkippedFiles? skipped = null, string? folder = null) =>
        [.. SourceScanner.Scan(new InputSettings { InputFolder = folder ?? Songs, IncludeSubfolders = true }, Path.Combine(temp.Path, "out"), unreadable, skipped)
            .Select(Path.GetFileName).Select(name => name!)];

    [Fact]
    public void DeletedFilesOfOtherSystems_AreNoSongs_ForTheScanAndTheWatchFolder()
    {
        Song("Song.gp");
        Song(".38 Special - Song.gp");
        Song("...And Justice for All", "One.gp");
        string[] leftovers =
        [
            Song(".trashed-1769000000-Song.gp"), Song(".pending-1769000000-New.gp"), Song(".Trash-1000", "files", "Old.gp"), Song(".Trashes", "501", "Old.gp"),
        ];
        Song("#RECYCLE", "Gone.gp");
        var skipped = new SkippedFiles();
        var unreadable = new List<string>();

        var found = Scan(unreadable, skipped);

        Assert.Equal(3, found.Count);
        Assert.Empty(unreadable);
        Assert.Equal("Not read: 2 hidden files.", skipped.Describe());
        var input = new InputSettings { InputFolder = Songs, IncludeSubfolders = true };
        using var watcher = new FolderWatcher(input, Path.Combine(temp.Path, "out"), _ => { });
        Assert.All(leftovers, path => Assert.False(watcher.IsSongFile(path), path));
        Assert.True(watcher.IsSongFile(Path.Combine(Songs, "...And Justice for All", "One.gp")));
    }

    [Fact]
    public void ABinChosenAsTheSongsFolder_IsStillRead()
    {
        Song(".Trash-1000", "Old.gp");

        Assert.Equal(["Old.gp"], Scan(folder: Path.Combine(Songs, ".Trash-1000")));
    }

    [Fact]
    public void AFolderNameThatEndsInADot_IsTheOnlyOneNamed_AndTheOthersAreRead()
    {
        Song("A", "a.gp");
        Song("C", "c.gp");
        // Only the \\?\ form keeps the dot at the end of a name.
        string odd = @"\\?\" + Path.Combine(Songs, "B.");
        Directory.CreateDirectory(odd);
        try
        {
            File.WriteAllBytes(odd + @"\b.gp", [1]);
            var unreadable = new List<string>();

            var found = Scan(unreadable);

            Assert.Equal(["a.gp", "c.gp"], found);
            Assert.Equal("B.", Path.GetFileName(Assert.Single(unreadable)));
        }
        finally
        {
            Directory.Delete(odd, true);
        }
    }
}
