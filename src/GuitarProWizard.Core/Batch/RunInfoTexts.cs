namespace GuitarProWizard.Core.Batch;

/// <summary>
/// The sentences about the time and the count of a run, in plain words: the expected time before it, "Making files: song 7 of 10"
/// and the time left while it goes on, and the Demo's own count and limit. One place, so a test can read every one.
/// </summary>
public static class RunInfoTexts
{
    /// <summary>
    /// Work (song file bytes, as TimeEstimator.WorkPerFile counts them) this PC is assumed to do per second until a run has
    /// measured its real speed. Measured in a Release build with the first-use settings over 12 generated songs of about 42 KB
    /// (4.1 to 4.3 s on 4 to 6 cores, 118,000 to 123,000 a second); 20 songs of 42 to 360 KB ran at about 207,000 a second, so a
    /// library of bigger songs finishes sooner than this says.
    /// </summary>
    public const double DefaultWorkPerSecond = 120_000;

    // The expected time is a guess, so it is said in round numbers: 5 seconds, then whole minutes, then 5 minutes.
    private const int SecondsStep = 5;
    private const int MinutesStepFrom = 10;
    private const int MinutesStep = 5;
    private const int SecondsPerMinute = 60;

    /// <summary>"Process takes about 2 minutes for 40 songs on this PC" (Preview is faster); "" when there is nothing to make. The Demo counts only the songs it saves.</summary>
    /// <param name="fileSizes">The song files' sizes, in the order of their names.</param>
    public static string ExpectedLine(IReadOnlyList<long> fileSizes, double workPerSecond, int? songLimit)
    {
        List<long> counted = (songLimit is int limit ? fileSizes.Take(limit) : fileSizes).ToList();
        if (counted.Count == 0 || workPerSecond <= 0)
        {
            return "";
        }

        double seconds = TimeEstimator.WorkPerFile(counted).Sum() / workPerSecond;
        string about = TimeEstimator.AboutText(RoundedForSaying(seconds));
        return $"Process takes {char.ToLowerInvariant(about[0])}{about[1..]} for {ResultWords.Songs(counted.Count)} on this PC";
    }

    /// <summary>
    /// "Making files: song 7 of 10" ("Making the plan: ..." for a Preview). The Demo's Process run counts the songs it saves,
    /// out of its limit; every other run counts the songs done, out of all of them.
    /// </summary>
    public static string MakingLine(bool previewOnly, int done, int total, int saved, int? songLimit)
    {
        if (total == 0)
        {
            return "Starting…";
        }

        bool isDemoRun = songLimit is not null && !previewOnly;
        int shownTotal = isDemoRun ? Math.Min(total, songLimit!.Value) : total;
        int shownDone = isDemoRun ? saved : done;
        int songNumber = Math.Min(shownDone + 1, shownTotal);
        return $"{(previewOnly ? "Making the plan" : "Making files")}: song {songNumber} of {shownTotal}";
    }

    /// <summary>"Demo: 6 of 10 songs saved".</summary>
    public static string DemoCountLine(int saved, int limit) => $"Demo: {Math.Min(saved, limit)} of {limit} songs saved";

    /// <summary>"Demo: 10 songs saved per run." under the drop zone.</summary>
    public static string DemoLimitLine(int limit) => $"Demo: {limit} songs saved per run.";

    /// <summary>
    /// "About 40 seconds left"; "" while the run has not measured enough to say (the estimator waits for enough finished work, and
    /// moves the shown time by at most a quarter per update, never below zero). Other messages of the run, such as "Stopping…", pass through.
    /// </summary>
    public static string TimeLeftLine(BatchProgress progress)
    {
        if (progress.TimeLeft is TimeSpan left)
        {
            return $"{TimeEstimator.AboutText(left)} left";
        }

        return progress.TimeLeftText == TimeEstimator.EstimatingText ? "" : progress.TimeLeftText;
    }

    private static TimeSpan RoundedForSaying(double seconds)
    {
        if (seconds < SecondsPerMinute)
        {
            return TimeSpan.FromSeconds(Math.Round(seconds / SecondsStep, MidpointRounding.AwayFromZero) * SecondsStep);
        }

        double minutes = seconds / SecondsPerMinute;
        double step = minutes < MinutesStepFrom ? 1 : MinutesStep;
        return TimeSpan.FromMinutes(Math.Round(minutes / step, MidpointRounding.AwayFromZero) * step);
    }
}
