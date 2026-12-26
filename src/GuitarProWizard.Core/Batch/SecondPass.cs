namespace GuitarProWizard.Core.Batch;

/// <summary>"Move chosen songs" runs only some songs of the last run; here its result gets the other songs back.</summary>
public static class SecondPass
{
    /// <summary>A run of only some songs replaces just those songs; the counts and the failed sentence are made again from all songs.</summary>
    public static void Merge(BatchResult result, IReadOnlyList<FileReport> lastFiles)
    {
        // The run's own "songs could not be made" sentence counts only its songs; it is made again from the merged songs below.
        string runFailedNotice = result.FailedNotice();
        string runExistingNotice = ExistingFilesSkips.Notice(result.Files);
        var rerun = result.Files.Select(file => file.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        result.Files = lastFiles.Where(file => !rerun.Contains(file.RelativePath))
            .Concat(result.Files)
            .OrderBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase)
            .ToList();
        // After a Preview the songs that were not moved are only planned: they do not count as made.
        result.Successful = result.Files.Count(file => file.Status == FileStatus.Success && !IsOnlyPlanned(file));
        result.Failed = result.Files.Count(file => file.Status == FileStatus.Failed);
        result.Skipped = result.Files.Count(file => file.Status == FileStatus.Skipped);
        result.Cancelled = result.Files.Count(file => file.Status == FileStatus.Cancelled);
        if (runFailedNotice.Length > 0)
        {
            result.Notices.Remove(runFailedNotice);
            result.NoticeActions.Remove(runFailedNotice);
        }

        string mergedFailedNotice = result.FailedNotice();
        if (mergedFailedNotice.Length > 0)
        {
            result.Notices.Insert(0, mergedFailedNotice);
            result.NoticeActions[mergedFailedNotice] = NoticeAction.ShowFailed;
        }

        CountExistingFilesAgain(result, runExistingNotice);
    }

    /// <summary>
    /// True when a song that waited for a key before this pass gets its row (with its picked key) back: the pass did not reach it, stopped it,
    /// could not make it or left it out for the Demo's limit. A song that still has an unclear key has a new row already.
    /// </summary>
    public static bool KeepsWaitingRow(string relativePath, IReadOnlyList<FileReport> files)
    {
        var report = files.FirstOrDefault(file => file.RelativePath.Equals(relativePath, StringComparison.OrdinalIgnoreCase));
        if (report == null)
        {
            return true;
        }

        bool isNotMoved = report.Status is FileStatus.Cancelled or FileStatus.Failed || report.LeftOutByLimit;
        return isNotMoved && !report.NeedsKeyChoice;
    }

    /// <summary>"Run again and replace" takes the songs of the joined list, so its notice counts that list too.</summary>
    private static void CountExistingFilesAgain(BatchResult result, string runNotice)
    {
        int place = result.Notices.IndexOf(runNotice);
        if (place >= 0)
        {
            result.Notices.RemoveAt(place);
            result.NoticeActions.Remove(runNotice);
        }

        string mergedNotice = ExistingFilesSkips.Notice(result.Files);
        if (mergedNotice.Length > 0)
        {
            result.Notices.Insert(place >= 0 ? place : result.Notices.Count, mergedNotice);
            result.NoticeActions[mergedNotice] = NoticeAction.RunAgainAndReplace;
        }
    }

    /// <summary>True for a song of a Preview that would be made: nothing of it was written.</summary>
    public static bool IsOnlyPlanned(FileReport file) =>
        file.Status == FileStatus.Success
        && file.Parts.Any(part => part.Status == FileStatus.Pending)
        && !file.Parts.Any(part => part.Status == FileStatus.Success);

    /// <param name="countPlanned">True also counts the parts a Preview would make.</param>
    public static int PartsMade(BatchResult result, bool countPlanned) =>
        result.Files.Sum(file => file.Parts.Count(part => HasMadeFiles(part) || (countPlanned && part.Status == FileStatus.Pending)));

    // A part whose only new file, its sheet, could not be made is done but made nothing.
    private static bool HasMadeFiles(PartReport part) =>
        part.Status == FileStatus.Success && (part.Outputs.Count == 0 || !part.Outputs.All(PartWriter.IsSkippedOutputText));

    public static string CardText(int songsMade, int songsPlanned) =>
        $"{ResultWords.Songs(songsMade)} made, {ResultWords.Songs(songsPlanned)} only planned";
}
