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

    /// <summary>The big line of the results card while there is nothing to count.</summary>
    public const string NoRunYet = "No run yet";

    private const string WaitingForSongsText = "Waiting for new songs…";
    private const string NoFailedSongsText = "No failed songs.";
    private const string NoSkippedSongsText = "No skipped songs.";
    private const string NoMatchText = "No song or part matches.";

    private const string RunIsGoingText = "Not ready yet: a run is going.";
    private const string FolderIsWatchedText = "Not ready yet: the watch folder is on. Press Stop first.";

    /// <summary>Why "Reset to the preset" is greyed during a run and while watching.</summary>
    private const string PresetWaitsText = "Not while songs are processed or a folder is watched.";

    private const string NoPresetToGoBackText = "There is no preset to go back to. Choose one on Start, under What to do.";

    /// <summary>Songs named in the notice about songs that are gone.</summary>
    private const int MostGoneSongsNamed = 5;

    /// <summary>"Process takes about 2 minutes for 40 songs on this PC" (Preview is faster); "" when there is nothing to make. The Demo counts only the songs it saves.</summary>
    /// <param name="fileSizes">The song files' sizes, in the order of their names.</param>
    /// <param name="isMeasured">False while no run with these settings has measured the speed: the line then says that it is a guess.</param>
    public static string ExpectedLine(IReadOnlyList<long> fileSizes, double workPerSecond, int? songLimit, bool isMeasured = true)
    {
        List<long> counted = (songLimit is int limit ? fileSizes.Take(limit) : fileSizes).ToList();
        if (counted.Count == 0 || workPerSecond <= 0)
        {
            return "";
        }

        double seconds = TimeEstimator.WorkPerFile(counted).Sum() / workPerSecond;
        string about = TimeEstimator.AboutText(RoundedForSaying(seconds));
        string time = $"{char.ToLowerInvariant(about[0])}{about[1..]}";
        return isMeasured
            ? $"Process takes {time} for {ResultWords.Songs(counted.Count)} on this PC"
            : $"First guess for {ResultWords.Songs(counted.Count)}: at least {time}. Very short parts, PDF sheets and practice speeds take longer.";
    }

    /// <summary>
    /// "Making files: song 7 of 10" ("Making the plan: ..." for a Preview). The Demo's Process run counts the songs it saves,
    /// out of its limit; every other run counts the songs done, out of all of them.
    /// </summary>
    public static string MakingLine(bool previewOnly, int done, int total, int saved, int? songLimit, bool isCatalogOnly = false)
    {
        if (total == 0)
        {
            return "Starting…";
        }

        bool isDemoRun = songLimit is not null && !previewOnly;
        int shownTotal = isDemoRun ? Math.Min(total, songLimit!.Value) : total;
        int shownDone = isDemoRun ? saved : done;
        int songNumber = Math.Min(shownDone + 1, shownTotal);
        string what = isCatalogOnly ? "Making the catalogue" : "Making files";
        return $"{(previewOnly ? "Making the plan" : what)}: song {songNumber} of {shownTotal}";
    }

    /// <summary>The stop label of a run: a catalogue run stops after a song, as it writes no parts.</summary>
    public static string StoppingText(bool isCatalogOnly) => isCatalogOnly ? "Stopping after the current song…" : "Stopping after the current part…";

    /// <summary>The Stop run tooltip of a run.</summary>
    public static string StopRunHint(bool isCatalogOnly, bool isWatching)
    {
        string watching = isWatching ? " and stop watching" : "";
        return isCatalogOnly
            ? $"Stop after the song being read{watching}; the catalogue is made of the songs read so far."
            : $"Stop after the part being written{watching}; files already written stay.";
    }

    /// <summary>"Demo: 6 of 10 songs saved".</summary>
    public static string DemoCountLine(int saved, int limit, bool isCatalogOnly = false) =>
        $"Demo: {Math.Min(saved, limit)} of {limit} songs {(isCatalogOnly ? "in the catalogue" : "saved")}";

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

    /// <summary>The big line of the results card: the watched folder, the line of the run that makes files, else the card's own text.</summary>
    public static string CardTitle(bool isWatching, string watchedFolderName, bool isMakingRun, string runningTitle, string filesText)
    {
        if (isWatching)
        {
            return $"Watching {watchedFolderName}";
        }

        return isMakingRun && runningTitle.Length > 0 ? runningTitle : filesText;
    }

    /// <summary>The time line under the card. A run of only some songs (moved songs, the watch folder, Run again and replace) counts them too, as the card counts more.</summary>
    public static string TimeLine(int? songsOfSmallRun, TimeSpan elapsed) => songsOfSmallRun is int songs
        ? $"Last run: {ResultWords.Songs(songs)} in {TimeEstimator.FormatDuration(elapsed)}"
        : $"Total time {TimeEstimator.FormatDuration(elapsed)}";

    /// <summary>How the summary line of the log ends.</summary>
    public static string SummaryTime(int? songsOfSmallRun, TimeSpan elapsed) => songsOfSmallRun is int songs
        ? $" (last run: {ResultWords.Songs(songs)} in {TimeEstimator.FormatDuration(elapsed)})."
        : $", in {TimeEstimator.FormatDuration(elapsed)}.";

    /// <summary>The card's own text once watching stops: a session that processed no song is as if nothing had run.</summary>
    public static string CardTextAfterWatching(string filesText, bool wasSongProcessed) => wasSongProcessed ? filesText : NoRunYet;

    /// <summary>The Demo's count and bar show while a run makes songs, not while Delete results or Undo moves files.</summary>
    public static bool ShowsDemoRun(bool isRunning, bool isMovingResults, string demoRunText) => isRunning && !isMovingResults && demoRunText.Length > 0;

    /// <summary>What the empty results table says. A filter that hides every row is named first, also while watching.</summary>
    public static string EmptyTableText(bool isWatching, bool isFilterHidingAll, string search, ResultChip chip, string emptyResultsText)
    {
        if (!isFilterHidingAll)
        {
            return isWatching ? WaitingForSongsText : emptyResultsText;
        }

        if (search.Trim().Length > 0)
        {
            return NoMatchText;
        }

        return chip == ResultChip.Skipped ? NoSkippedSongsText : NoFailedSongsText;
    }

    /// <summary>"3 of 12 songs" beside the search box: the song rows left of those of the chosen view; "" while the box is empty.</summary>
    public static string SearchCountLine(string search, int shownSongs, int songsOfView)
    {
        if (search.Trim().Length == 0)
        {
            return "";
        }

        return shownSongs == 0 ? NoMatchText : $"{shownSongs} of {ResultWords.Songs(songsOfView)}";
    }

    /// <summary>Why the buttons that start work are greyed: a run, the watch folder, else the first wrong setting. Null when nothing is in the way.</summary>
    /// <param name="firstProblem">The first wrong setting; "" when all are right or when the button does not need them.</param>
    public static string? NotReadyReason(bool isRunning, bool isWatching, string firstProblem)
    {
        if (isRunning)
        {
            return RunIsGoingText;
        }

        if (isWatching)
        {
            return FolderIsWatchedText;
        }

        return firstProblem.Length > 0 ? $"Not ready yet: {firstProblem}" : null;
    }

    /// <summary>The tooltip of "Reset to the preset": why it is greyed, or what it puts back.</summary>
    /// <param name="presetName">The preset to go back to; null when there is none.</param>
    public static string ResetToPresetHint(string? presetName, bool isIdle)
    {
        if (!isIdle)
        {
            return PresetWaitsText;
        }

        return presetName is null ? NoPresetToGoBackText : $"Put the settings of \"{presetName}\" back. The songs folder and the save folder stay.";
    }

    /// <summary>The notice of "Move chosen songs" about picked songs that are not in the songs folder any more.</summary>
    public static string GoneSongsNotice(IReadOnlyList<string> goneSongs)
    {
        string names = string.Join(", ", goneSongs.Take(MostGoneSongsNamed).Select(Path.GetFileName));
        string more = goneSongs.Count > MostGoneSongsNamed ? $" and {goneSongs.Count - MostGoneSongsNamed} more" : "";
        string start = goneSongs.Count == 1 ? "1 song was not moved, because it is" : $"{goneSongs.Count} songs were not moved, because they are";
        return $"{start} no longer in the songs folder: {names}{more}. Press Preview or Process to read the folder again.";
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
