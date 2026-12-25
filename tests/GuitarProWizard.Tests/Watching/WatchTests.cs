using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Watching;

namespace GuitarProWizard.Tests.Watching;

public class WatchTests
{
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(2);
    private static readonly DateTime Start = new(2026, 10, 8, 1, 0, 0);
    private const string Song = @"C:\Songs\Riff.gp5";

    private static FileLook Present(long size, bool readable = true) => new(true, readable, size, Start);

    [Fact]
    public void WatchedFiles_FileStillChanging_IsNotReady()
    {
        var watched = new WatchedFiles(Quiet);
        watched.Notice(Song, Start);

        Assert.Empty(watched.TakeSettled(Start.AddSeconds(1), _ => Present(100)));
    }

    [Fact]
    public void WatchedFiles_QuietFileWithSameSizeTwice_IsReady()
    {
        var watched = new WatchedFiles(Quiet);
        watched.Notice(Song, Start);

        Assert.Empty(watched.TakeSettled(Start.AddSeconds(3), _ => Present(100)));
        Assert.Equal([Song], watched.TakeSettled(Start.AddSeconds(4), _ => Present(100)));
        Assert.Equal(0, watched.Count);
    }

    [Fact]
    public void WatchedFiles_GrowingFile_WaitsUntilItStopsGrowing()
    {
        var watched = new WatchedFiles(Quiet);
        watched.Notice(Song, Start);

        Assert.Empty(watched.TakeSettled(Start.AddSeconds(3), _ => Present(100)));
        Assert.Empty(watched.TakeSettled(Start.AddSeconds(4), _ => Present(200)));
        Assert.Equal([Song], watched.TakeSettled(Start.AddSeconds(5), _ => Present(200)));
    }

    [Fact]
    public void WatchedFiles_LockedFile_WaitsUntilItCanBeOpened()
    {
        var watched = new WatchedFiles(Quiet);
        watched.Notice(Song, Start);

        watched.TakeSettled(Start.AddSeconds(3), _ => Present(100, readable: false));
        Assert.Empty(watched.TakeSettled(Start.AddSeconds(4), _ => Present(100, readable: false)));
        Assert.Equal([Song], watched.TakeSettled(Start.AddSeconds(5), _ => Present(100)));
    }

    [Fact]
    public void WatchedFiles_DeletedFile_IsForgotten()
    {
        var watched = new WatchedFiles(Quiet);
        watched.Notice(Song, Start);

        Assert.Empty(watched.TakeSettled(Start.AddSeconds(3), _ => new FileLook(false, false, 0, DateTime.MinValue)));
        Assert.Equal(0, watched.Count);
    }

    [Fact]
    public void FolderWatcher_OnlySongFilesOutsideTheSaveFolder_Count()
    {
        using var folder = new TempFolder("gpw-watch-rules");
        string output = Path.Combine(folder.Path, "Practice parts");
        var input = new InputSettings { InputFolder = folder.Path, FileTypes = [".gp5", ".mid"] };
        using var watcher = new FolderWatcher(input, output, _ => { });

        Assert.True(watcher.IsSongFile(Path.Combine(folder.Path, "Riff.gp5")));
        Assert.False(watcher.IsSongFile(Path.Combine(output, "Riff - 01.gp5")));
        Assert.False(watcher.IsSongFile(Path.Combine(folder.Path, "Riff.gp5.crdownload")));
        Assert.False(watcher.IsSongFile(Path.Combine(folder.Path, "notes.txt")));
    }

    [Fact]
    public void FolderWatcher_AMidiFileEndingRmi_IsASongFileWhenMidIsChosen()
    {
        using var folder = new TempFolder("gpw-watch-rmi");
        var input = new InputSettings { InputFolder = folder.Path, FileTypes = [".mid"] };
        using var watcher = new FolderWatcher(input, Path.Combine(folder.Path, "out"), _ => { });

        Assert.True(watcher.IsSongFile(Path.Combine(folder.Path, "Riff.RMI")));
        Assert.False(watcher.IsSongFile(Path.Combine(folder.Path, "Riff.gp")));
    }

    [Fact]
    public void FolderWatcher_AHiddenSongFile_IsNotASongFile()
    {
        using var folder = new TempFolder("gpw-watch-hidden");
        var input = new InputSettings { InputFolder = folder.Path, FileTypes = [".gp"] };
        using var watcher = new FolderWatcher(input, Path.Combine(folder.Path, "out"), _ => { });
        string path = Path.Combine(folder.Path, "Hidden.gp");
        File.WriteAllBytes(path, [1]);
        File.SetAttributes(path, FileAttributes.Hidden);

        Assert.False(watcher.IsSongFile(path));
    }

    [Fact]
    public async Task FolderWatcher_NewSongCopiedIn_IsReportedOnce()
    {
        using var folder = new TempFolder("gpw-watch-copy");
        var input = new InputSettings { InputFolder = folder.Path, FileTypes = [".gp"] };
        var reported = new List<string>();
        using var watcher = new FolderWatcher(input, Path.Combine(folder.Path, "out"), songs =>
        {
            lock (reported)
            {
                reported.AddRange(songs);
            }
        });

        byte[] song = TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 2.6 3.6 5.6 |"));
        await File.WriteAllBytesAsync(Path.Combine(folder.Path, "New song.gp"), song);
        for (int wait = 0; wait < 100 && reported.Count == 0; wait++)
        {
            await Task.Delay(100);
        }

        await Task.Delay(1500);
        lock (reported)
        {
            Assert.Equal(["New song.gp"], reported);
        }
    }

    [Fact]
    public async Task FolderWatcher_FolderWithSongsMovedIn_ReportsItsSongs()
    {
        using var folder = new TempFolder("gpw-watch-folder");
        using var outside = new TempFolder("gpw-watch-folder-source");
        string album = Path.Combine(outside.Path, "Album");
        Directory.CreateDirectory(album);
        byte[] song = TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 2.6 3.6 5.6 |"));
        await File.WriteAllBytesAsync(Path.Combine(album, "One.gp"), song);
        File.SetLastWriteTime(Path.Combine(album, "One.gp"), DateTime.Now.AddDays(-30));
        var input = new InputSettings { InputFolder = folder.Path, FileTypes = [".gp"], IncludeSubfolders = true };
        var reported = new List<string>();
        using var watcher = new FolderWatcher(input, Path.Combine(folder.Path, "out"), songs =>
        {
            lock (reported)
            {
                reported.AddRange(songs);
            }
        });

        Directory.Move(album, Path.Combine(folder.Path, "Album"));
        for (int wait = 0; wait < 100 && reported.Count == 0; wait++)
        {
            await Task.Delay(100);
        }

        lock (reported)
        {
            Assert.Equal([Path.Combine("Album", "One.gp")], reported);
        }
    }

    [Fact]
    public async Task FolderWatcher_NewSongInASubfolder_ReportsOnlyThatSong()
    {
        using var folder = new TempFolder("gpw-watch-subfolder");
        string rock = Path.Combine(folder.Path, "Rock");
        Directory.CreateDirectory(rock);
        byte[] song = TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 2.6 3.6 5.6 |"));
        await File.WriteAllBytesAsync(Path.Combine(rock, "One.gp"), song);
        await File.WriteAllBytesAsync(Path.Combine(rock, "Two.gp"), song);
        var input = new InputSettings { InputFolder = folder.Path, FileTypes = [".gp"], IncludeSubfolders = true };
        var reported = new List<string>();
        using var watcher = new FolderWatcher(input, Path.Combine(folder.Path, "out"), songs =>
        {
            lock (reported)
            {
                reported.AddRange(songs);
            }
        });

        await File.WriteAllBytesAsync(Path.Combine(rock, "Three.gp"), song);
        File.Delete(Path.Combine(rock, "Two.gp"));
        for (int wait = 0; wait < 100 && reported.Count == 0; wait++)
        {
            await Task.Delay(100);
        }

        await Task.Delay(1500);
        lock (reported)
        {
            Assert.Equal([Path.Combine("Rock", "Three.gp")], reported);
        }
    }
}
