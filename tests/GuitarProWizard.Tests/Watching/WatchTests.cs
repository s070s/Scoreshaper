using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Watching;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Watching;

public class WatchTests
{
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(2);
    private static readonly DateTime Start = new(2026, 10, 8, 1, 0, 0);
    private const string Song = @"C:\Songs\Riff.gp5";

    private static FileLook Present(long size, bool readable = true) => new(true, readable, size, Start);

    private static TimeSpan At(int seconds) => TimeSpan.FromSeconds(seconds);

    // The clock on the wall goes back an hour in autumn; a waiting time measured with it would take an hour.
    [Theory]
    [InlineData("GuitarProWizard.Core", "Watching", "FolderWatcher.cs")]
    [InlineData("GuitarProWizard.Cli", "", "Program.cs")]
    public void WaitingTimes_AreNotMeasuredWithTheClockOnTheWall(string project, string folder, string file)
    {
        Assert.DoesNotContain("DateTime.Now", AppSource.File("..", project, folder, file), StringComparison.Ordinal);
    }

    [Fact]
    public void WatchedFiles_FileStillChanging_IsNotReady()
    {
        var watched = new WatchedFiles(Quiet);
        watched.Notice(Song, At(0));

        Assert.Empty(watched.TakeSettled(At(1), _ => Present(100)));
    }

    [Fact]
    public void WatchedFiles_QuietFileWithSameSizeTwice_IsReady()
    {
        var watched = new WatchedFiles(Quiet);
        watched.Notice(Song, At(0));

        Assert.Empty(watched.TakeSettled(At(3), _ => Present(100)));
        Assert.Equal([Song], watched.TakeSettled(At(4), _ => Present(100)));
        Assert.Equal(0, watched.Count);
    }

    [Fact]
    public void WatchedFiles_GrowingFile_WaitsUntilItStopsGrowing()
    {
        var watched = new WatchedFiles(Quiet);
        watched.Notice(Song, At(0));

        Assert.Empty(watched.TakeSettled(At(3), _ => Present(100)));
        Assert.Empty(watched.TakeSettled(At(4), _ => Present(200)));
        Assert.Equal([Song], watched.TakeSettled(At(5), _ => Present(200)));
    }

    [Fact]
    public void WatchedFiles_EmptyFile_WaitsUntilItHasContent()
    {
        var watched = new WatchedFiles(Quiet);
        watched.Notice(Song, At(0));

        Assert.Empty(watched.TakeSettled(At(3), _ => Present(0)));
        Assert.Empty(watched.TakeSettled(At(4), _ => Present(0)));
        Assert.Empty(watched.TakeSettled(At(5), _ => Present(1)));
        Assert.Equal([Song], watched.TakeSettled(At(6), _ => Present(1)));
        Assert.Empty(watched.TakeSettled(At(9), _ => Present(1)));
    }

    [Fact]
    public void WatchedFiles_LockedFile_WaitsUntilItCanBeOpened()
    {
        var watched = new WatchedFiles(Quiet);
        watched.Notice(Song, At(0));

        watched.TakeSettled(At(3), _ => Present(100, readable: false));
        Assert.Empty(watched.TakeSettled(At(4), _ => Present(100, readable: false)));
        Assert.Equal([Song], watched.TakeSettled(At(5), _ => Present(100)));
    }

    [Fact]
    public void WatchedFiles_DeletedFile_IsForgotten()
    {
        var watched = new WatchedFiles(Quiet);
        watched.Notice(Song, At(0));

        Assert.Empty(watched.TakeSettled(At(3), _ => new FileLook(false, false, 0, DateTime.MinValue)));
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

    [Fact]
    public void FolderWatcher_AMacCompanionFile_IsNotASongFile()
    {
        using var folder = new TempFolder("gpw-watch-mac");
        var input = new InputSettings { InputFolder = folder.Path, FileTypes = [".gp"] };
        using var watcher = new FolderWatcher(input, Path.Combine(folder.Path, "out"), _ => { });

        Assert.False(watcher.IsSongFile(Path.Combine(folder.Path, "._Song.gp")));
    }

    /// <summary>Watched files with one song that was handed over complete: 100 bytes, written at Start.</summary>
    private static WatchedFiles WithAHandedOverSong()
    {
        var watched = new WatchedFiles(Quiet);
        watched.Notice(Song, At(0));
        watched.TakeSettled(At(3), _ => Present(100));
        watched.TakeSettled(At(4), _ => Present(100));
        return watched;
    }

    [Theory]
    [InlineData(100, 0, false)]
    [InlineData(100, 2, false)]
    [InlineData(100, 3600, false)]
    [InlineData(100, -3602, false)]
    [InlineData(100, 600, true)]
    [InlineData(101, 0, true)]
    [InlineData(101, 3600, true)]
    public void WatchedFiles_ASecondLook_NoticesOnlyAChangedSong(long size, int secondsLater, bool isNoticed)
    {
        var watched = WithAHandedOverSong();

        watched.NoticeIfChanged(Song, size, Start.AddSeconds(secondsLater), At(1200));

        Assert.Equal(isNoticed ? 1 : 0, watched.Count);
    }

    [Fact]
    public void WatchedFiles_ASecondLook_NoticesANewSongAndOneThatWasDeletedAndPutBack_ButNotOneFromTheStart()
    {
        var watched = WithAHandedOverSong();
        watched.Remember(@"C:\Songs\There.gp", 50, Start);

        watched.NoticeIfChanged(@"C:\Songs\There.gp", 50, Start, At(0));
        Assert.Equal(0, watched.Count);
        watched.NoticeIfChanged(@"C:\Songs\Old.gp", 100, Start.AddDays(-30), At(0));
        Assert.Equal(1, watched.Count);
        watched.Forget(Song);
        watched.NoticeIfChanged(Song, 100, Start, At(0));
        Assert.Equal(2, watched.Count);
    }

    /// <summary>A watcher whose error the test can raise.</summary>
    private sealed class TestWatcher(string path) : FileSystemWatcher(path)
    {
        public void Fail(Exception error) => OnError(new ErrorEventArgs(error));
    }

    /// <summary>A folder watcher with a clock of the test's own, so no test waits for the quiet time.</summary>
    private sealed class WatchRig : IDisposable
    {
        private TimeSpan now = TimeSpan.Zero;

        public WatchRig(TempFolder folder, Func<string, IEnumerable<string>>? listFolder = null)
        {
            Input = Path.Combine(folder.Path, "songs");
            Directory.CreateDirectory(Input);
            var settings = new InputSettings { InputFolder = Input, FileTypes = [".gp"], IncludeSubfolders = true };
            Watcher = new FolderWatcher(settings, Path.Combine(folder.Path, "out"), Reported.AddRange, Reachable.Add,
                Make, () => now, listFolder);
        }

        public string Input { get; }
        public FolderWatcher Watcher { get; }
        public List<string> Reported { get; } = [];
        public List<bool> Reachable { get; } = [];
        public List<TestWatcher> Made { get; } = [];
        public bool RefusesANewWatcher { get; set; }

        private FileSystemWatcher Make(string path)
        {
            if (RefusesANewWatcher)
            {
                throw new IOException("The drive is not ready.");
            }

            Made.Add(new TestWatcher(path));
            return Made[^1];
        }

        public void Look(int secondsLater = 3)
        {
            now += TimeSpan.FromSeconds(secondsLater);
            Watcher.LookNow();
        }

        /// <summary>Looks until a song is reported, giving Windows a moment to send its changes; then a few times more.</summary>
        public async Task LookUntilReported()
        {
            for (int tries = 0; tries < 40 && Reported.Count == 0; tries++)
            {
                await Task.Delay(20);
                Look();
            }

            Look();
            Look();
        }

        public void Dispose() => Watcher.Dispose();
    }

    [Fact]
    public void FolderWatcher_AfterMissedChanges_FindsASongWithAnOldWriteTime()
    {
        using var folder = new TempFolder("gpw-watch-rescan");
        // There before watching starts, so it has no change of its own.
        Directory.CreateDirectory(Path.Combine(folder.Path, "songs"));
        File.WriteAllBytes(Path.Combine(folder.Path, "songs", "There.gp"), [1]);
        using var rig = new WatchRig(folder);
        rig.Look(0);
        // No change reaches the watcher: only the look through the folder can find the song.
        rig.Made[0].EnableRaisingEvents = false;
        string song = Path.Combine(rig.Input, "Old.gp");
        File.WriteAllBytes(song, [1, 2]);
        File.SetLastWriteTime(song, new DateTime(2020, 1, 1));

        rig.Made[0].Fail(new InternalBufferOverflowException());
        rig.Look();
        rig.Look();
        rig.Look();

        Assert.Equal(["Old.gp"], rig.Reported);
    }

    [Fact]
    public void FolderWatcher_AfterAnError_StartsANewWatcher_AndTriesAgainEveryFewSeconds()
    {
        using var folder = new TempFolder("gpw-watch-error");
        using var rig = new WatchRig(folder);
        rig.Look(0);
        rig.RefusesANewWatcher = true;

        rig.Made[0].Fail(new IOException("The network name is no longer available."));
        rig.Look();
        rig.Look();

        Assert.Equal([false], rig.Reachable);
        rig.RefusesANewWatcher = false;
        rig.Look(6);
        Assert.Equal(2, rig.Made.Count);
        Assert.Equal([false, true], rig.Reachable);
    }

    [Fact]
    public async Task FolderWatcher_SongsFolderRenamed_SaysSoOnce_AndGoesOnWhenItIsBack()
    {
        using var folder = new TempFolder("gpw-watch-gone");
        using var rig = new WatchRig(folder);
        rig.Look(0);
        string away = rig.Input + "-away";

        Directory.Move(rig.Input, away);
        rig.Look();
        rig.Look();
        Assert.Equal([false], rig.Reachable);
        Directory.Move(away, rig.Input);
        rig.Look(6);
        File.WriteAllBytes(Path.Combine(rig.Input, "Back.gp"), [1]);
        await rig.LookUntilReported();

        Assert.Equal([false, true], rig.Reachable);
        Assert.Equal(["Back.gp"], rig.Reported);
    }

    [Fact]
    public async Task FolderWatcher_FolderMovedIn_TakesItsSongsFromTheListing()
    {
        using var folder = new TempFolder("gpw-watch-listing");
        using var outside = new TempFolder("gpw-watch-listing-source");
        string album = Path.Combine(outside.Path, "Album");
        Directory.CreateDirectory(Path.Combine(album, "Locked"));
        File.WriteAllBytes(Path.Combine(album, "One.gp"), [1]);
        File.WriteAllBytes(Path.Combine(album, "Locked", "Two.gp"), [1]);
        // The listing leaves out what it cannot open, as the listing of a run does.
        using var rig = new WatchRig(folder, moved => [Path.Combine(moved, "One.gp")]);
        rig.Look(0);

        Directory.Move(album, Path.Combine(rig.Input, "Album"));
        await rig.LookUntilReported();

        Assert.Equal([Path.Combine("Album", "One.gp")], rig.Reported);
    }
}
