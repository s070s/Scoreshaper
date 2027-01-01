using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Watching;

namespace GuitarProWizard.Tests.Watching;

/// <summary>What follows a group of the watch folder: songs left out earlier, songs that are gone, and songs that could not be read.</summary>
public sealed class WatchFollowUpTests : IDisposable
{
    private readonly TempFolder temp = new("watch-follow-up");
    private readonly string input;
    private readonly string output;

    public WatchFollowUpTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
        Directory.CreateDirectory(output);
    }

    public void Dispose() => temp.Dispose();

    /// <summary>A report of a song whose file is there, with one saved file of its own.</summary>
    private FileReport Song(string name, FileStatus status = FileStatus.Success, bool replaced = false)
    {
        string source = Path.Combine(input, name);
        string saved = Path.Combine(output, name + ".saved");
        File.WriteAllText(source, "song");
        File.WriteAllText(saved, "part");
        var part = new PartReport { Status = status, ReplacedFiles = replaced };
        part.Outputs.Add(saved);
        return new FileReport { SourcePath = source, RelativePath = name, Status = status, Parts = [part] };
    }

    private FileReport LeftOut(string name, string sameMusicAs)
    {
        var report = Song(name, FileStatus.Skipped);
        report.Parts = [];
        report.SameMusicAs = sameMusicAs;
        return report;
    }

    [Fact]
    public void AChangedSong_CallsInTheSongsLeftOutForIt_AndACalledSongCallsNobody()
    {
        var session = new WatchSession();
        var copy = LeftOut("B.gp", "A.gp");
        var partly = Song("C.gp");
        partly.Parts.Add(new PartReport { Status = FileStatus.Skipped, SkippedAcrossSongs = true, SameAs = PartRegister.Describe("A.gp", "", 1) });
        session.Add([copy, partly, LeftOut("D.gp", "B.gp")], []);

        var called = session.SongsLeftOutFor([Song("A.gp", replaced: true)]);
        var calledByTheCalled = session.SongsLeftOutFor([Song("B.gp", replaced: true)]);
        var calledByItsOwnChange = session.SongsLeftOutFor([Song("B.gp", replaced: true)]);

        Assert.Equal(["B.gp", "C.gp"], called.Order());
        Assert.Empty(calledByTheCalled);
        Assert.Equal(["D.gp"], calledByItsOwnChange);
    }

    [Fact]
    public void ASongThatWroteOverNothing_CallsNobody()
    {
        var session = new WatchSession();
        session.Add([LeftOut("B.gp", "A.gp")], []);

        Assert.Empty(session.SongsLeftOutFor([Song("A.gp")]));
    }

    [Fact]
    public void AGoneSongFile_IsNamedOnce_AndACapitalLetterIsNotGone()
    {
        var session = new WatchSession();
        var riff = Song("Riff.gp");
        var other = Song("Other.gp");
        session.Add([riff, other], []);
        File.Move(riff.SourcePath, Path.Combine(input, "Renamed.gp"));
        File.Move(other.SourcePath, Path.Combine(input, "OTHER.gp"));

        var first = session.SongsGone(input);
        var second = session.SongsGone(input);

        Assert.Equal([("Riff.gp", 1)], first);
        Assert.Empty(second);
    }

    [Fact]
    public void ASongGoneBeforeTheStart_OrAFolderThatIsAway_IsNotNamed()
    {
        var early = Song("Early.gp");
        File.Delete(early.SourcePath);
        var session = new WatchSession();
        session.Seed([early], input, output);
        session.Add([Song("Late.gp")], []);

        var whileAway = session.SongsGone(Path.Combine(temp.Path, "unplugged"));
        var whileThere = session.SongsGone(input);

        Assert.Empty(whileAway);
        Assert.Empty(whileThere);
    }

    [Fact]
    public void TheLinesOfGoneSongs_CountTheFiles()
    {
        Assert.Equal(@"The song file of New\Riff.gp is gone (renamed, moved or deleted). Its 4 files are kept in the save folder.",
            WatchBatch.GoneSongLine(@"New\Riff.gp", 4));
        Assert.Equal("The song files of 5 songs are gone (renamed, moved or deleted). Their files are kept in the save folder; log.txt names the songs.",
            WatchBatch.GoneSongsLine(5));
    }

    /// <summary>A watcher of the songs folder with a clock and a reader of the test's own.</summary>
    private FolderWatcher Watch(Func<TimeSpan> clock, Action<string> read, List<string> reported)
    {
        var settings = new InputSettings { InputFolder = input, FileTypes = [".gp"] };
        return new FolderWatcher(settings, output, songs =>
        {
            lock (reported)
            {
                reported.AddRange(songs);
            }
        }, clock: clock, readWhole: read, tryAgainAfter: TimeSpan.FromMilliseconds(20));
    }

    private static async Task WaitUntil(Func<bool> isDone)
    {
        for (int tries = 0; tries < 250 && !isDone(); tries++)
        {
            await Task.Delay(20);
        }
    }

    [Fact]
    public async Task ASongThatFailsTwiceAndThenReads_IsReportedOnce()
    {
        string path = Path.Combine(input, "Cloud.gp");
        File.WriteAllText(path, "song");
        var reported = new List<string>();
        var now = TimeSpan.Zero;
        int reads = 0;
        using var watcher = Watch(() => now, _ =>
        {
            if (++reads < 3)
            {
                throw new IOException("not fetched yet");
            }
        }, reported);
        watcher.LookNow();

        watcher.TryAgain([path]);
        await WaitUntil(() =>
        {
            now += TimeSpan.FromSeconds(3);
            watcher.LookNow();
            return reported.Count > 0;
        });
        await Task.Delay(100);
        now += TimeSpan.FromSeconds(3);
        watcher.LookNow();

        Assert.Equal(["Cloud.gp"], reported);
        Assert.Equal(3, reads);
    }

    [Fact]
    public async Task ASongThatIsGone_IsForgotten()
    {
        var reported = new List<string>();
        int reads = 0;
        using var watcher = Watch(() => TimeSpan.Zero, path =>
        {
            reads++;
            throw new FileNotFoundException(path);
        }, reported);

        watcher.TryAgain([Path.Combine(input, "Gone.gp")]);
        await WaitUntil(() => reads > 0);
        await Task.Delay(100);

        Assert.Equal(1, reads);
        Assert.Empty(reported);
    }

    [Fact]
    public async Task WhileOneSongIsStillBeingRead_ANewOneIsReported_AndStoppingDoesNotWait()
    {
        var reported = new List<string>();
        var now = TimeSpan.Zero;
        using var reading = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var watcher = Watch(() => now, _ =>
        {
            reading.Set();
            release.Wait(TimeSpan.FromSeconds(20));
        }, reported);
        watcher.LookNow();
        watcher.TryAgain([Path.Combine(input, "Slow.gp")]);
        Assert.True(reading.Wait(TimeSpan.FromSeconds(5)));

        File.WriteAllText(Path.Combine(input, "New.gp"), "song");
        await WaitUntil(() =>
        {
            now += TimeSpan.FromSeconds(3);
            watcher.LookNow();
            return reported.Count > 0;
        });
        watcher.Dispose();

        Assert.False(release.IsSet);
        Assert.Equal(["New.gp"], reported);
        release.Set();
    }
}
