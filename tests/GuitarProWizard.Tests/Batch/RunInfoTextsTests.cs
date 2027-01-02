using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.Tests.Batch;

public class RunInfoTextsTests
{
    private const int SongSize = 1000;
    private const double SongsPerSecond = 1;

    /// <summary>Songs that all have the same size, so the work per song is that size.</summary>
    private static long[] Songs(int count) => Enumerable.Repeat((long)SongSize, count).ToArray();

    // ----- Before a run: "Process takes about 2 minutes for 40 songs on this PC" -----

    [Theory]
    [InlineData(40, "Process takes about 40 seconds for 40 songs on this PC")]
    [InlineData(42, "Process takes about 40 seconds for 42 songs on this PC")]
    [InlineData(43, "Process takes about 45 seconds for 43 songs on this PC")]
    [InlineData(2, "Process takes a few seconds for 2 songs on this PC")]
    [InlineData(58, "Process takes about 1 minute for 58 songs on this PC")]
    [InlineData(120, "Process takes about 2 minutes for 120 songs on this PC")]
    [InlineData(90, "Process takes about 2 minutes for 90 songs on this PC")]
    public void ExpectedLine_SaysSecondsUnderAMinuteAndMinutesAbove(int songs, string expected)
    {
        // One song per second of work, so the expected seconds equal the song count.
        Assert.Equal(expected, RunInfoTexts.ExpectedLine(Songs(songs), SongSize * SongsPerSecond, null));
    }

    [Theory]
    [InlineData(740, "About 10 minutes")]
    [InlineData(760, "About 15 minutes")]
    [InlineData(4800, "About 1 hour 20 minutes")]
    [InlineData(7200, "About 2 hours")]
    public void ExpectedLine_RoundsLongRunsToFiveMinutes(int seconds, string expectedTime)
    {
        string line = RunInfoTexts.ExpectedLine(Songs(seconds), SongSize * SongsPerSecond, null);

        Assert.Equal($"Process takes {char.ToLowerInvariant(expectedTime[0])}{expectedTime[1..]} for {seconds:N0} songs on this PC", line);
    }

    [Fact]
    public void ExpectedLine_OneSongIsSingular()
    {
        Assert.Equal("Process takes about 1 minute for 1 song on this PC", RunInfoTexts.ExpectedLine(Songs(1), SongSize / 60.0, null));
    }

    [Fact]
    public void ExpectedLine_TheDemoCountsOnlyTheSongsItSaves()
    {
        Assert.Equal("Process takes about 10 seconds for 10 songs on this PC", RunInfoTexts.ExpectedLine(Songs(40), SongSize * SongsPerSecond, 10));
        Assert.Equal("Process takes about 5 seconds for 5 songs on this PC", RunInfoTexts.ExpectedLine(Songs(5), SongSize * SongsPerSecond, 10));
    }

    [Fact]
    public void ExpectedLine_TheDefaultSpeedFitsAReleaseRunOfTwelveSmallSongs()
    {
        // 12 generated songs of about 42 KB (505,632 bytes in all) took 4.1 to 4.3 s in a Release run on this PC (SS-V2-CHECK-SPEED).
        long[] twelveSongs = Enumerable.Repeat(42_136L, 12).ToArray();

        Assert.Equal("Process takes about 5 seconds for 12 songs on this PC", RunInfoTexts.ExpectedLine(twelveSongs, RunInfoTexts.DefaultWorkPerSecond, null));
    }

    [Fact]
    public void ExpectedLine_IsEmptyWithNothingToMake()
    {
        Assert.Equal("", RunInfoTexts.ExpectedLine([], SongSize, null));
        Assert.Equal("", RunInfoTexts.ExpectedLine(Songs(3), 0, null));
    }

    [Fact]
    public void ExpectedLine_OneGiantFileDoesNotMakeItLonger()
    {
        // The estimator caps a file at 20 typical files, so 3 songs and one giant one count as 3 + 20 songs of work.
        long[] sizes = [1000, 1000, 1000, 328_000_000];

        Assert.Equal("Process takes about 25 seconds for 4 songs on this PC", RunInfoTexts.ExpectedLine(sizes, 1000, null));
    }

    // ----- While running: "Making files: song 7 of 10" -----

    [Theory]
    [InlineData(false, 6, 40, "Making files: song 7 of 40")]
    [InlineData(false, 40, 40, "Making files: song 40 of 40")]
    [InlineData(true, 0, 5, "Making the plan: song 1 of 5")]
    [InlineData(false, 0, 0, "Starting…")]
    public void MakingLine_CountsTheSongBeingMade(bool previewOnly, int done, int total, string expected)
    {
        Assert.Equal(expected, RunInfoTexts.MakingLine(previewOnly, done, total, done, null));
    }

    [Theory]
    [InlineData(false, 8, 40, 6, "Making files: song 7 of 10")]
    [InlineData(false, 12, 40, 10, "Making files: song 10 of 10")]
    [InlineData(false, 2, 5, 2, "Making files: song 3 of 5")]
    [InlineData(true, 3, 40, 3, "Making the plan: song 4 of 40")]
    public void MakingLine_TheDemoCountsSavedSongsOutOfItsLimit(bool previewOnly, int done, int total, int saved, string expected)
    {
        Assert.Equal(expected, RunInfoTexts.MakingLine(previewOnly, done, total, saved, 10));
    }

    // ----- While running: "About 40 seconds left" -----

    private static BatchProgress Progress(TimeSpan? left, string timeText) =>
        new(1, 10, "", 1, 0, 0, 0.1, TimeSpan.FromSeconds(5), timeText, null, false, TimeLeft: left);

    [Fact]
    public void TimeLeftLine_SaysAboutTheMeasuredTime()
    {
        Assert.Equal("About 40 seconds left", RunInfoTexts.TimeLeftLine(Progress(TimeSpan.FromSeconds(40), "about 40 s left")));
        Assert.Equal("About 3 minutes left", RunInfoTexts.TimeLeftLine(Progress(TimeSpan.FromSeconds(170), "about 2 min 50 s left")));
        Assert.Equal("A few seconds left", RunInfoTexts.TimeLeftLine(Progress(TimeSpan.FromSeconds(2), "about 2 s left")));
    }

    [Fact]
    public void TimeLeftLine_SaysNothingUntilTheRunHasMeasuredEnough()
    {
        Assert.Equal("", RunInfoTexts.TimeLeftLine(Progress(null, TimeEstimator.EstimatingText)));
    }

    [Fact]
    public void TimeLeftLine_OtherMessagesOfTheRunPassThrough()
    {
        Assert.Equal("Stopping after the current part…", RunInfoTexts.TimeLeftLine(Progress(null, "Stopping after the current part…")));
    }

    // ----- The Demo: "Demo: 6 of 10 songs saved" and the limit under the drop zone -----

    [Fact]
    public void DemoCountLine_NeverCountsPastTheLimit()
    {
        Assert.Equal("Demo: 0 of 10 songs saved", RunInfoTexts.DemoCountLine(0, 10));
        Assert.Equal("Demo: 6 of 10 songs saved", RunInfoTexts.DemoCountLine(6, 10));
        Assert.Equal("Demo: 10 of 10 songs saved", RunInfoTexts.DemoCountLine(11, 10));
    }

    [Fact]
    public void DemoLimitLine_StatesTheLimit()
    {
        Assert.Equal("Demo: 10 songs saved per run.", RunInfoTexts.DemoLimitLine(10));
    }

    [Theory]
    [InlineData(1162, "First guess for 1,162 songs: at least about 20 minutes.")]
    [InlineData(1, "First guess for 1 song: at least a few seconds.")]
    public void ExpectedLine_BeforeAMeasuredRun_SaysThatItGuesses(int songs, string start)
    {
        string line = RunInfoTexts.ExpectedLine(Songs(songs), SongSize * SongsPerSecond, null, isMeasured: false);

        Assert.Equal($"{start} Very short parts, PDF sheets and practice speeds take longer.", line);
    }

    [Fact]
    public void ExpectedLine_AGuessCountsOnlyTheSongsTheDemoSaves() =>
        Assert.StartsWith("First guess for 10 songs: at least about 10 seconds.", RunInfoTexts.ExpectedLine(Songs(40), SongSize * SongsPerSecond, 10, isMeasured: false));
}
