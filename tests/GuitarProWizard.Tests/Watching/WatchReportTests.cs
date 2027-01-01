using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Watching;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Watching;

/// <summary>log.txt of a watch session grows line by line, and report.csv is written at most every half minute and at the end.</summary>
public sealed class WatchReportTests : IDisposable
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly TempFolder temp = new("watch-report");
    private readonly Clock clock = new();
    private readonly WatchSession session;
    private readonly string folder;

    public WatchReportTests()
    {
        session = new WatchSession(clock);
        folder = session.EnsureReportFolder(temp.Path, new DateTime(2026, 1, 1, 12, 0, 0));
    }

    public void Dispose() => temp.Dispose();

    private void RunBatch(string song, string logLine)
    {
        session.Add([new FileReport { RelativePath = song, SourcePath = song, Status = FileStatus.Success }], [logLine]);
        session.SaveReport(writeCatalog: false);
    }

    private string Report() => File.ReadAllText(Path.Combine(folder, ReportWriter.ReportFileName));

    private string[] Log() => File.ReadAllLines(Path.Combine(folder, ReportWriter.LogFileName));

    [Fact]
    public void TwoSessionsThatStartInTheSameSecond_KeepAReportEach()
    {
        var other = new WatchSession(clock);

        string otherFolder = other.EnsureReportFolder(temp.Path, new DateTime(2026, 1, 1, 12, 0, 0));
        RunBatch("a.gp", "one");
        other.Add([new FileReport { RelativePath = "b.gp", SourcePath = "b.gp", Status = FileStatus.Success }], ["two"]);
        other.SaveReport(writeCatalog: false);

        Assert.NotEqual(folder, otherFolder);
        Assert.Equal(["one"], Log());
        Assert.Equal(["two"], File.ReadAllLines(Path.Combine(otherFolder, ReportWriter.LogFileName)));
    }

    [Fact]
    public void ThreeBatchesAndTheEnd_HoldTheSameAsAFullRebuild()
    {
        RunBatch("b.gp", "one");
        RunBatch("a.gp", "two");
        RunBatch("b.gp", "three");
        session.End();

        Assert.Equal(ReportWriter.BuildCsv(session.Files, temp.Path), Report());
        Assert.Equal(["one", "two", "three"], Log());
    }

    [Fact]
    public void TheReport_IsWrittenAtMostEveryHalfMinute_AndTheLogAtOnce()
    {
        RunBatch("a.gp", "one");
        clock.Now = clock.Now.AddSeconds(29);
        RunBatch("b.gp", "two");

        Assert.DoesNotContain("b.gp", Report());
        Assert.Equal(["one", "two"], Log());

        clock.Now = clock.Now.AddSeconds(1);
        RunBatch("c.gp", "three");

        Assert.Contains("b.gp", Report());
        Assert.Contains("c.gp", Report());
    }

    [Fact]
    public void WrittenLogLines_LeaveMemory()
    {
        RunBatch("a.gp", "one");

        Assert.Empty(session.UnwrittenLogLines);
    }

    [Fact]
    public void ABatchThatEndsAfterWatchingStopped_IsWrittenAtOnce()
    {
        RunBatch("a.gp", "one");
        session.End();

        RunBatch("b.gp", "two");

        Assert.Contains("b.gp", Report());
    }

    [Fact]
    public void StoppingAndClosing_EndTheSession()
    {
        string watch = AppSource.File("ViewModels", "MainViewModel.Watch.cs");

        Assert.Contains("EndWatchSession();", AppSource.Method(watch, "private void StopWatching("));
        Assert.Contains("EndWatchSession();", AppSource.Method(watch, "public void Dispose("));
        Assert.Contains("watchSession?.End();", AppSource.Method(watch, "private void EndWatchSession("));
    }
}
