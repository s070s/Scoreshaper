namespace GuitarProWizard.Core.Batch;

/// <summary>"Move chosen songs" runs only some songs of the last run; here its result gets the other songs back.</summary>
public static class SecondPass
{
    /// <summary>A run of only some songs replaces just those songs; the counts and the sentences counted from songs are made again from all songs.</summary>
    public static void Merge(BatchResult result, IReadOnlyList<FileReport> lastFiles)
    {
        // The run's own sentences count only its songs; each is made again from the merged songs below.
        string runFailedNotice = result.FailedNotice();
        string runExistingNotice = ExistingFilesSkips.Notice(result.Files);
        string runStoppedNotice = result.StoppedBecause.Length > 0 || result.WasCancelled ? StoppedNotice(result) : "";
        string runSheetsNotice = SheetsNotice(result);
        string runMusicNotice = BatchProcessor.NoNewMusicNotice(result.Files);
        string runKeysNotice = BatchProcessor.UnclearKeyNotice(result.SongsNeedingKeyChoice.Count());
        var runFiles = result.Files;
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

        // A song that waited and was not moved keeps its row with the key list, so it still counts as waiting.
        int keptWaiting = lastFiles.Count(file => file.NeedsKeyChoice && rerun.Contains(file.RelativePath) && KeepsWaitingRow(file.RelativePath, runFiles));
        int afterFailed = mergedFailedNotice.Length > 0 ? 1 : 0;
        Recount(result, runStoppedNotice, StoppedNotice(result), NoticeAction.None, afterFailed);
        Recount(result, runSheetsNotice, SheetsNotice(result), NoticeAction.None, result.Notices.Count);
        // "Run again and replace" takes the songs of the joined list, so its notice counts that list too.
        Recount(result, runExistingNotice, ExistingFilesSkips.Notice(result.Files), NoticeAction.RunAgainAndReplace, result.Notices.Count);
        Recount(result, runMusicNotice, BatchProcessor.NoNewMusicNotice(result.Files), NoticeAction.None, result.Notices.Count);
        string mergedKeysNotice = BatchProcessor.UnclearKeyNotice(result.SongsNeedingKeyChoice.Count() + keptWaiting);
        Recount(result, runKeysNotice, mergedKeysNotice, NoticeAction.ChooseKeys, result.Notices.Count);
    }

    // The number of stopped songs decides, not WasCancelled, which belongs to the small run only.
    private static string StoppedNotice(BatchResult result)
    {
        if (result.StoppedBecause.Length > 0)
        {
            return BatchProcessor.DiskStoppedNotice(result);
        }

        // Songs the disk stopped in an earlier run were not stopped by the user.
        bool isStoppedByUser = result.Cancelled > 0 && !result.Files.Any(file => file.StoppedByDisk);
        return isStoppedByUser ? RunSizeNotices.StoppedNotice(result, previewOnly: false) : "";
    }

    private static string SheetsNotice(BatchResult result) =>
        result.SheetsMissing > 0 ? BatchProcessor.MissingSheetsNotice(result.SheetsMissing) : "";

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

    /// <summary>Puts the sentence of the joined list where the run's own one stood, or at <paramref name="newPlace"/> when the run had none.</summary>
    private static void Recount(BatchResult result, string runNotice, string mergedNotice, NoticeAction action, int newPlace)
    {
        int place = result.Notices.IndexOf(runNotice);
        if (place >= 0)
        {
            result.Notices.RemoveAt(place);
            result.NoticeActions.Remove(runNotice);
        }

        if (mergedNotice.Length == 0)
        {
            return;
        }

        result.Notices.Insert(Math.Min(place >= 0 ? place : newPlace, result.Notices.Count), mergedNotice);
        if (action != NoticeAction.None)
        {
            result.NoticeActions[mergedNotice] = action;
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
