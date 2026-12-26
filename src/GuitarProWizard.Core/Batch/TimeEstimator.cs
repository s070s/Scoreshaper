using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Batch;

/// <summary>
/// Time-left estimate (spec section 10). Work per file = its size in bytes; a running file counts by step.
/// Speed = finished work ÷ elapsed time over a recent window (this also covers parallel files).
/// Thread-safe; the clock is injectable for tests.
/// </summary>
public sealed class TimeEstimator
{
    public const string EstimatingText = "Estimating…";
    // The first estimate waits for enough finished work: on 10,000 files, one finished file after 3 s gave "7 h 14 min
    // left" for a run that took 1 h 22 min.
    private const int FilesBeforeEstimate = 10;
    private const double ShareBeforeEstimate = 0.01;
    private static readonly TimeSpan TimeBeforeEstimate = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan SpeedWindow = TimeSpan.FromSeconds(30);
    // The shown time may move at most this share per update, so it never jumps wildly.
    private const double MaximumChangePerUpdate = 0.25;

    private readonly object gate = new();
    private readonly Func<TimeSpan> clock;
    private long totalWork;
    private readonly Dictionary<int, double> runningWork = [];
    private readonly Queue<(TimeSpan Time, double Done)> samples = new();
    private double finishedWork;
    private int filesFinished;
    private TimeSpan? lastShownLeft;

    public TimeEstimator(long totalWork, Func<TimeSpan> clock)
    {
        this.totalWork = Math.Max(1, totalWork);
        this.clock = clock;
    }

    public TimeSpan Elapsed => clock();

    // One file may count as at most this many typical (median) files. A single giant file (seen: a 328 MB MIDI file
    // among 100 KB ones) would otherwise hold most of the "work" and make every estimate wrong.
    private const long LargestFileInMedians = 20;

    /// <summary>Work per file: its size in bytes, with oversized files capped.</summary>
    public static long[] WorkPerFile(IReadOnlyList<long> fileSizes)
    {
        if (fileSizes.Count == 0)
        {
            return [];
        }

        long median = Math.Max(1, fileSizes.Order().ElementAt(fileSizes.Count / 2));
        long cap = median * LargestFileInMedians;
        return fileSizes.Select(size => Math.Clamp(size, 1, cap)).ToArray();
    }

    /// <summary>Share of all work done, 0..1.</summary>
    public double Fraction
    {
        get
        {
            lock (gate)
            {
                return Math.Clamp(DoneWork() / totalWork, 0, 1);
            }
        }
    }

    /// <summary>Sets how much of a running file is done (0..1 of its size).</summary>
    public void SetFileProgress(int fileId, long fileWork, double fileFraction)
    {
        lock (gate)
        {
            runningWork[fileId] = fileWork * Math.Clamp(fileFraction, 0, 1);
        }
    }

    /// <summary>Adds to (or, when negative, takes from) the work still to do, such as the songs a Demo run will not reach.</summary>
    public void ChangeTotalWork(long change)
    {
        lock (gate)
        {
            totalWork = Math.Max(1, totalWork + change);
        }
    }

    public void FinishFile(int fileId, long fileWork)
    {
        lock (gate)
        {
            runningWork.Remove(fileId);
            finishedWork += fileWork;
            filesFinished++;
        }
    }

    /// <summary>Time left, or null while still estimating.</summary>
    public TimeSpan? EstimateTimeLeft()
    {
        lock (gate)
        {
            TimeSpan now = clock();
            double done = DoneWork();
            samples.Enqueue((now, done));
            while (samples.Count > 2 && now - samples.Peek().Time > SpeedWindow)
            {
                samples.Dequeue();
            }

            bool enoughWork = filesFinished >= FilesBeforeEstimate || done / totalWork >= ShareBeforeEstimate;
            bool tooEarly = now < TimeBeforeEstimate || !enoughWork;
            if (tooEarly || done <= 0)
            {
                return null;
            }

            TimeSpan raw = RawTimeLeft(now, done);
            TimeSpan shown = Smooth(raw);
            lastShownLeft = shown;
            return shown;
        }
    }

    public string TimeLeftText() => TimeLeftText(EstimateTimeLeft());

    public static string TimeLeftText(TimeSpan? left) =>
        left == null ? EstimatingText : $"about {FormatDuration(left.Value)} left";

    /// <summary>Work done per second since the start, or null before anything is done. A finished run's value is the speed of this PC.</summary>
    public double? AverageSpeed()
    {
        lock (gate)
        {
            double done = DoneWork();
            double seconds = clock().TotalSeconds;
            return done > 0 && seconds > 0 ? done / seconds : null;
        }
    }

    /// <summary>
    /// The speed of this PC as a finished run shows it: the work of the songs it made, over its time. Null when those songs are less than half
    /// of the run's work, because the time then says little about making songs.
    /// </summary>
    public static double? SpeedOfMadeSongs(IReadOnlyList<FileReport> files, IReadOnlyList<long> work, TimeSpan elapsed)
    {
        var songs = files.Zip(work, (file, size) => (file, size)).Where(song => !song.file.LeftOutByLimit).ToList();
        long askedWork = songs.Sum(song => song.size);
        long madeWork = songs.Where(song => song.file.Status == FileStatus.Success).Sum(song => song.size);
        double seconds = elapsed.TotalSeconds;
        bool isMostlyMade = madeWork > 0 && madeWork * 2 >= askedWork;
        return isMostlyMade && seconds > 0 ? madeWork / seconds : null;
    }

    private const int FewSeconds = 5;

    /// <summary>"A few seconds", "About 12 seconds", "About 1 minute", "About 3 minutes", "About 1 hour 15 minutes": a time in plain words.</summary>
    public static string AboutText(TimeSpan duration)
    {
        if (duration.TotalSeconds < FewSeconds)
        {
            return "A few seconds";
        }

        int seconds = (int)Math.Round(duration.TotalSeconds, MidpointRounding.AwayFromZero);
        if (seconds < 60)
        {
            return $"About {seconds} seconds";
        }

        int minutes = (int)Math.Round(duration.TotalMinutes, MidpointRounding.AwayFromZero);
        if (minutes < 60)
        {
            return $"About {Counted(minutes, "minute")}";
        }

        string hours = Counted(minutes / 60, "hour");
        return minutes % 60 == 0 ? $"About {hours}" : $"About {hours} {Counted(minutes % 60, "minute")}";
    }

    private static string Counted(int number, string word) => Counts.Of(number, word);

    public static string FormatDuration(TimeSpan duration)
    {
        int totalSeconds = Math.Max(0, (int)Math.Round(duration.TotalSeconds));
        int minutes = totalSeconds / 60;
        int seconds = totalSeconds % 60;
        if (minutes >= 60)
        {
            return $"{minutes / 60} h {minutes % 60} min";
        }

        return minutes > 0 ? $"{minutes} min {seconds} s" : $"{seconds} s";
    }

    private double DoneWork() => finishedWork + runningWork.Values.Sum();

    private TimeSpan RawTimeLeft(TimeSpan now, double done)
    {
        double remaining = Math.Max(0, totalWork - done);
        var oldest = samples.Peek();
        double windowSeconds = (now - oldest.Time).TotalSeconds;
        double windowWork = done - oldest.Done;
        // A short or idle window says little; fall back to the average speed since the start.
        double speed = windowSeconds >= 5 && windowWork > 0
            ? windowWork / windowSeconds
            : done / Math.Max(0.001, now.TotalSeconds);
        return TimeSpan.FromSeconds(remaining / speed);
    }

    private TimeSpan Smooth(TimeSpan raw)
    {
        if (lastShownLeft == null)
        {
            return raw;
        }

        double previous = lastShownLeft.Value.TotalSeconds;
        double allowedChange = Math.Max(2, previous * MaximumChangePerUpdate);
        double limited = Math.Clamp(raw.TotalSeconds, previous - allowedChange, previous + allowedChange);
        return TimeSpan.FromSeconds(Math.Max(0, limited));
    }
}
