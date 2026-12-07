using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.Tests.Batch;

public class TimeEstimatorTests
{
    private sealed class FakeClock
    {
        public TimeSpan Now { get; set; }
    }

    [Fact]
    public void ChangeTotalWork_MovesTheFractionAndTheTimeLeft()
    {
        var clock = new FakeClock();
        var estimator = new TimeEstimator(1000, () => clock.Now);
        estimator.FinishFile(0, 100);

        estimator.ChangeTotalWork(-900);

        Assert.Equal(1, estimator.Fraction);
        estimator.ChangeTotalWork(900);
        Assert.Equal(0.1, estimator.Fraction, 6);
    }

    [Fact]
    public void StartsWithEstimating()
    {
        var clock = new FakeClock();
        var estimator = new TimeEstimator(1000, () => clock.Now);

        clock.Now = TimeSpan.FromSeconds(1);
        estimator.SetFileProgress(0, 100, 0.5);

        Assert.Equal(TimeEstimator.EstimatingText, estimator.TimeLeftText());
    }

    [Fact]
    public void SteadySpeed_GivesExactTime()
    {
        var clock = new FakeClock();
        var estimator = new TimeEstimator(1000, () => clock.Now);

        for (int file = 0; file < 4; file++)
        {
            clock.Now += TimeSpan.FromSeconds(10);
            estimator.FinishFile(file, 100);
            estimator.EstimateTimeLeft();
        }

        // 400 of 1000 done in 40 s → 600 left at 10 per second = 60 s.
        Assert.Equal(60, estimator.EstimateTimeLeft()!.Value.TotalSeconds, 1);
    }

    [Fact]
    public void MixedFileSizes_UseBytesNotFileCount()
    {
        var clock = new FakeClock();
        var estimator = new TimeEstimator(1000, () => clock.Now);

        clock.Now = TimeSpan.FromSeconds(10);
        estimator.FinishFile(0, 100);
        clock.Now = TimeSpan.FromSeconds(50);
        estimator.FinishFile(1, 400);

        // 500 bytes in 50 s → 500 left = 50 s.
        Assert.Equal(50, estimator.EstimateTimeLeft()!.Value.TotalSeconds, 1);
    }

    [Fact]
    public void ParallelFiles_CountRunningWork()
    {
        var clock = new FakeClock();
        var estimator = new TimeEstimator(1000, () => clock.Now);

        clock.Now = TimeSpan.FromSeconds(10);
        estimator.SetFileProgress(0, 200, 0.5);
        estimator.SetFileProgress(1, 200, 0.5);

        // 200 done in 10 s (two files at once) → 800 left = 40 s.
        Assert.Equal(40, estimator.EstimateTimeLeft()!.Value.TotalSeconds, 1);
    }

    [Fact]
    public void NeverNegative()
    {
        var clock = new FakeClock();
        var estimator = new TimeEstimator(100, () => clock.Now);

        clock.Now = TimeSpan.FromSeconds(5);
        estimator.FinishFile(0, 300);

        Assert.True(estimator.EstimateTimeLeft()!.Value >= TimeSpan.Zero);
        Assert.Equal(1, estimator.Fraction);
    }

    [Fact]
    public void NoWildJumps()
    {
        var clock = new FakeClock();
        var estimator = new TimeEstimator(1000, () => clock.Now);
        clock.Now = TimeSpan.FromSeconds(10);
        estimator.FinishFile(0, 100);
        double first = estimator.EstimateTimeLeft()!.Value.TotalSeconds;

        clock.Now = TimeSpan.FromSeconds(11);
        estimator.FinishFile(1, 500);
        double second = estimator.EstimateTimeLeft()!.Value.TotalSeconds;

        Assert.True(second >= first * 0.75 - 2);
    }

    [Fact]
    public void FormatsPlainText()
    {
        Assert.Equal("3 min 20 s", TimeEstimator.FormatDuration(TimeSpan.FromSeconds(200)));
        Assert.Equal("45 s", TimeEstimator.FormatDuration(TimeSpan.FromSeconds(45)));
    }

    [Theory]
    [InlineData(2, "A few seconds")]
    [InlineData(12, "About 12 seconds")]
    [InlineData(59.6, "About 1 minute")]
    [InlineData(60, "About 1 minute")]
    [InlineData(150, "About 3 minutes")]
    [InlineData(3600, "About 1 hour")]
    [InlineData(4500, "About 1 hour 15 minutes")]
    [InlineData(-5, "A few seconds")]
    public void AboutText_IsPlainWords(double seconds, string expected)
    {
        Assert.Equal(expected, TimeEstimator.AboutText(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void AverageSpeed_IsWorkDonePerSecond()
    {
        var clock = new FakeClock();
        var estimator = new TimeEstimator(1000, () => clock.Now);
        Assert.Null(estimator.AverageSpeed());

        clock.Now = TimeSpan.FromSeconds(20);
        estimator.FinishFile(0, 500);

        Assert.Equal(25, estimator.AverageSpeed()!.Value, 6);
    }

    [Fact]
    public void TimeLeftText_SaysEstimatingWithoutATime()
    {
        Assert.Equal(TimeEstimator.EstimatingText, TimeEstimator.TimeLeftText(null));
        Assert.Equal("about 45 s left", TimeEstimator.TimeLeftText(TimeSpan.FromSeconds(45)));
    }

    [Fact]
    public void WorkPerFile_CapsOneGiantFile()
    {
        // Median size is 120 bytes, so no file counts as more than 20 × 120.
        long[] work = TimeEstimator.WorkPerFile([100, 120, 90, 328_000_000]);

        Assert.Equal([100, 120, 90, 2_400], work);
    }
}
