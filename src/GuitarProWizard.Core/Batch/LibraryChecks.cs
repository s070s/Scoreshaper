using GuitarProWizard.Core.Duplicates;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Batch;

/// <summary>An exact copy that went to the Recycle Bin, and the full path of the file that stays for it.</summary>
public sealed record MovedCopy(FileReport Report, string KeptPath);

/// <summary>
/// The library checks of a run (spec "Library"): exact copies before songs are processed, and songs (or, with
/// "Also across songs", parts) with the same music after. Of exact copies the file with the shortest name is kept (see
/// <see cref="ExactCopies"/>); of songs with the same music the first one in the song order (see <see cref="SongOrder"/>)
/// whose files are saved.
/// </summary>
public static class LibraryChecks
{
    /// <summary>Ends the reason of an exact copy that really went to the Recycle Bin.</summary>
    public const string MovedToRecycleBinEnding = "; moved to the Recycle Bin.";

    /// <summary>Ends the reason of an exact copy that stays because nobody can be asked: the command line without its move option.</summary>
    public const string LeftInPlaceEnding = "; the command line leaves it in place unless --move-copies is given.";

    /// <summary>How the reasons of an exact copy and of a song with the same music begin.</summary>
    public const string ExactCopyReasonStart = "Exact copy of";
    public const string SameMusicReasonStart = "Same music as";

    /// <summary>
    /// Marks exact copies as skipped (and in Process moves them to the Recycle Bin when chosen, after the window's
    /// question). Returns the indexes of the reports that must not be processed. With "Keep" nothing is left out; the
    /// copies only name their original, for the catalog. A watch batch holds only the new songs, so it gives
    /// <paramref name="allSongs"/> (every song of the songs folder, with the folder it was scanned from): a new song
    /// is a copy when any song of the folder has the same bytes, and only the songs of <paramref name="reports"/> are marked.
    /// </summary>
    public static HashSet<int> MarkExactCopies(FileReport[] reports, CopyMode mode, bool previewOnly, RunLog log, IReadOnlyList<string>? allSongs = null, string inputFolder = "",
        List<MovedCopy>? movedCopies = null, Func<string, string>? moveToRecycleBin = null, IReadOnlySet<string>? savedSongs = null,
        CancellationToken cancel = default)
    {
        var skipped = new HashSet<int>();
        var relativeByPath = reports.ToDictionary(report => report.SourcePath, report => report.RelativePath, StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> found;
        try
        {
            found = ExactCopies.Find(allSongs ?? reports.Select(report => report.SourcePath).ToList(), savedSongs, cancel);
        }
        catch (OperationCanceledException)
        {
            // Nothing is asked or moved; the run marks every song as stopped.
            return skipped;
        }

        var copies = found.Where(copy => relativeByPath.ContainsKey(copy.Key))
            .ToDictionary(copy => copy.Key, copy => copy.Value, StringComparer.OrdinalIgnoreCase);
        if (cancel.IsCancellationRequested)
        {
            return skipped;
        }

        string NameInSongsFolder(string path) =>
            relativeByPath.TryGetValue(path, out string? relative) ? relative : Path.GetRelativePath(inputFolder, path);
        bool mayMove = mode != CopyMode.RecycleBin || previewOnly || MayMoveCopies(copies, NameInSongsFolder);
        for (int index = 0; index < reports.Length; index++)
        {
            // A Stop during the question or between two moves: nothing more is moved.
            if (cancel.IsCancellationRequested)
            {
                break;
            }

            var report = reports[index];
            if (!copies.TryGetValue(report.SourcePath, out string? original))
            {
                continue;
            }

            report.ExactCopyOf = NameInSongsFolder(original);
            if (mode == CopyMode.Keep)
            {
                continue;
            }

            report.Status = FileStatus.Skipped;
            report.Reason = CopyReason(report, mode, previewOnly, mayMove, moveToRecycleBin ?? RecycleBin.Move);
            if (report.Reason.EndsWith(MovedToRecycleBinEnding, StringComparison.Ordinal))
            {
                movedCopies?.Add(new MovedCopy(report, original));
            }

            log.Write($"Skipped: {report.RelativePath} — {report.Reason}");
            skipped.Add(index);
        }

        return skipped;
    }

    /// <summary>The line the command line prints about copies that stayed; "" when none did.</summary>
    public static string LeftInPlaceNotice(IReadOnlyList<FileReport> files)
    {
        int count = files.Count(file => file.Reason.EndsWith(LeftInPlaceEnding, StringComparison.Ordinal));
        if (count == 0)
        {
            return "";
        }

        string copies = count == 1 ? "1 exact copy stays" : $"{count} exact copies stay";
        string them = count == 1 ? "it" : "them";
        return $"{copies} in place. Add --move-copies to move {them} to the Recycle Bin.";
    }

    /// <summary>
    /// Asks before Process moves copies to the Recycle Bin; true when there is nothing to ask (no copy that can be moved). Without a question the copies
    /// stay: nobody said yes.
    /// </summary>
    private static bool MayMoveCopies(Dictionary<string, string> copies, Func<string, string> nameInSongsFolder)
    {
        var movable = copies.Where(copy => RecycleBin.HasRecycleBin(copy.Key)).ToList();
        if (movable.Count == 0)
        {
            return true;
        }

        var question = RecycleBinQuestion.Current;
        if (question == null)
        {
            return false;
        }

        // Only the originals of copies that really can move are named.
        // With their folders, because copies often have the same name in another folder.
        var keptNames = movable.Select(copy => nameInSongsFolder(copy.Value)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase).ToList();
        return question.Ask(movable.Count, keptNames);
    }

    private static string CopyReason(FileReport report, CopyMode mode, bool previewOnly, bool mayMove, Func<string, string> moveToRecycleBin)
    {
        string reason = $"{ExactCopyReasonStart} {report.ExactCopyOf}";
        if (mode != CopyMode.RecycleBin)
        {
            return reason + ".";
        }

        bool canBeAsked = RecycleBinQuestion.Current != null;
        if (previewOnly)
        {
            return canBeAsked ? reason + "; Process moves it to the Recycle Bin." : reason + LeftInPlaceEnding;
        }

        if (!mayMove)
        {
            return canBeAsked ? reason + "; you chose not to move it to the Recycle Bin." : reason + LeftInPlaceEnding;
        }

        string problem = moveToRecycleBin(report.SourcePath);
        return problem.Length == 0
            ? reason + MovedToRecycleBinEnding
            : $"{reason}; it could not be moved to the Recycle Bin: {problem}";
    }

    /// <summary>
    /// Finds songs whose music equals an earlier song's. Only a song whose files are saved can be the original; fingerprints
    /// that are equal are confirmed by reading both files again and comparing their full music text, so only songs that
    /// truly sound the same are marked. With skipSameMusic, such a song counts as skipped and, in Process, the files it
    /// wrote in this run are deleted. Preview never deletes: its file list only names the files Process would write, which
    /// may be older files already on disk. A watch batch also gives <paramref name="earlierSongs"/> (the songs the watch
    /// session already processed): they can be the original of a song of the batch, and they are never changed.
    /// Returns the songs that were left out before writing for a song that has not saved their music.
    /// </summary>
    public static List<FileReport> MarkSameMusic(FileReport[] reports, bool skipSameMusic, bool previewOnly, IReadOnlyList<FileReport>? earlierSongs = null)
    {
        var batch = reports.ToHashSet();
        var songs = reports.Concat(SavedEarlierSongs(reports, earlierSongs)).ToList();
        var groups = songs
            .Where(report => report.Facts != null && report.Facts.MusicFingerprint.Length > 0)
            .GroupBy(report => report.Facts!.MusicFingerprint)
            .Where(group => group.Count() > 1);
        foreach (var group in groups)
        {
            var ordered = group.OrderBy(batch.Contains).ThenBy(report => report, SongOrder.SavedFirst).ToList();
            var (original, originalText) = FirstReadableSavedSong(ordered);
            if (original == null)
            {
                continue;
            }

            var others = ordered.Where(report => report != original && batch.Contains(report))
                .Where(report => IsLeftOutBeforeWriting(report) || HasSavedFiles(report));
            foreach (var report in others)
            {
                // A song left out before it was written was already confirmed against the song it names.
                bool isConfirmed = IsLeftOutBeforeWriting(report) && report.SameMusicAs == original.RelativePath;
                if (!isConfirmed && MusicTextOrNull(report.SourcePath) != originalText)
                {
                    continue;
                }

                report.SameMusicAs = original.RelativePath;
                if (skipSameMusic)
                {
                    SkipAsSameMusic(report, original, previewOnly);
                }
            }
        }

        var savedNames = songs.Where(HasSavedFiles).Select(song => song.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return reports.Where(report => IsLeftOutBeforeWriting(report) && !savedNames.Contains(report.SameMusicAs)).ToList();
    }

    private static bool IsLeftOutBeforeWriting(FileReport report) => report.Status == FileStatus.Skipped && report.SameMusicAs.Length > 0;

    /// <summary>The song's files are saved (Preview: would be): it is done, or it was left alone because they exist.</summary>
    internal static bool HasSavedFiles(FileReport report) =>
        report.Status == FileStatus.Success
        || (report.Status == FileStatus.Skipped && report.Parts.Any(part => part.Reason == PartWriter.ExistsReason));

    /// <summary>The earlier songs of a watch session that are not in the batch and whose files are still on disk.</summary>
    internal static IEnumerable<FileReport> SavedEarlierSongs(FileReport[] reports, IReadOnlyList<FileReport>? earlierSongs)
    {
        var batchNames = reports.Select(report => report.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return (earlierSongs ?? []).Where(song => !batchNames.Contains(song.RelativePath) && HasSavedFiles(song) && AreFilesOnDisk(song));
    }

    private static bool AreFilesOnDisk(FileReport song)
    {
        var files = song.Parts
            .SelectMany(part => part.Outputs.Concat(part.ExistingFiles))
            .Append(song.SongSheet)
            .Where(Path.IsPathRooted)
            .ToList();
        return files.Count > 0 && files.All(File.Exists);
    }

    /// <summary>The first song of the group whose files are saved and whose own file can still be read, with its music.</summary>
    private static (FileReport? Song, string? MusicText) FirstReadableSavedSong(List<FileReport> ordered)
    {
        foreach (var song in ordered.Where(HasSavedFiles))
        {
            string? musicText = MusicTextOrNull(song.SourcePath);
            if (musicText != null)
            {
                return (song, musicText);
            }
        }

        return (null, null);
    }

    private static void SkipAsSameMusic(FileReport report, FileReport original, bool previewOnly)
    {
        if (!previewOnly)
        {
            // Only files this run wrote: the outputs of parts that were written successfully.
            var writtenFiles = report.Parts.Where(part => part.Status == FileStatus.Success).SelectMany(part => part.Outputs);
            foreach (string output in writtenFiles.Append(report.SongSheet).ToList())
            {
                RemoveLeftOutFile(output, report.Warnings);
            }
        }

        report.Parts.Clear();
        report.SongSheet = "";
        report.Status = FileStatus.Skipped;
        report.Reason = SameMusicReason(report.SameMusicAs, SavedAsText(original), IsOnlyPlanned(original));
    }

    /// <summary>"Same music as X." or, when the kept file is known, "Same music as X, saved as Y."; a file a Preview only plans "will be saved as".</summary>
    public static string SameMusicReason(string original, string savedAs, bool isPlanned = false)
    {
        string verb = isPlanned ? "will be saved as" : "saved as";
        return savedAs.Length > 0 ? $"{SameMusicReasonStart} {original}, {verb} {savedAs}." : $"{SameMusicReasonStart} {original}.";
    }

    private static bool IsOnlyPlanned(FileReport report) => report.Parts.Any(part => part.Status == FileStatus.Pending);

    /// <summary>The first file the song's written parts have ("and 2 more parts" when it has several), or "" when it wrote none.</summary>
    private static string SavedAsText(FileReport report)
    {
        var written = report.Parts.Where(part => IsWritten(part) && FirstSavedFileName(part).Length > 0).ToList();
        if (written.Count == 0)
        {
            return "";
        }

        string firstFile = FirstSavedFileName(written[0]);
        int others = written.Count - 1;
        return others switch
        {
            0 => firstFile,
            1 => $"{firstFile} and 1 more part",
            _ => $"{firstFile} and {others} more parts",
        };
    }

    /// <summary>
    /// A part left out because an earlier part of the same song has the same music names the file that part was saved
    /// as (nothing is named when that part was not written). Safe to call again after the run's other checks.
    /// </summary>
    public static void NameKeptParts(FileReport report)
    {
        foreach (var part in report.Parts.Where(part => part.Status == FileStatus.Skipped && !part.SkippedAcrossSongs && part.SameAs.Length > 0))
        {
            var kept = report.Parts.FirstOrDefault(other => other.Group == part.Group && DuplicateRemover.PartNamePrefix + other.PartNumber == part.SameAs);
            if (kept == null)
            {
                continue;
            }

            // A kept part that itself was left out because another song has the music points to where that music is saved.
            string savedAs = IsWritten(kept) ? FirstSavedFileName(kept) : "";
            part.Reason = kept.SkippedAcrossSongs ? kept.Reason : SameMusicReason(part.SameAs, savedAs, kept.Status == FileStatus.Pending);
        }
    }

    /// <summary>
    /// "Also across songs": of all parts with exactly the same music for the same instrument families, only the first
    /// written one stays (songs in the song order, then parts in order; "Keep" = Last and "Copies to keep" choose otherwise),
    /// unless an earlier run into this save folder already kept that music for another song. The other written parts are
    /// skipped and their files deleted; parts skipped while the run went on get the final part as "Same as". A file the
    /// list of earlier runs names and this run wrote again is never deleted.
    /// </summary>
    public static void MarkSamePartsAcrossSongs(
        FileReport[] reports, DuplicateSettings duplicates, PartRegister register, bool previewOnly, RunLog log, IReadOnlyList<FileReport>? earlierSongs = null)
    {
        // Songs in the song order and parts in the order they were added, the same order the register used.
        var parts = reports.Order(SongOrder.Instance).SelectMany(report => report.Parts.Select(part => (Report: report, Part: part)))
            .Where(entry => entry.Part.MusicKey.Length > 0 && (IsWritten(entry.Part) || entry.Part.SkippedAcrossSongs));
        // For each song: the parts that are taken away although their sheet may stand in the song PDF already.
        var takenFromSongPdf = new Dictionary<FileReport, int>();
        foreach (var group in parts.GroupBy(entry => (entry.Part.InstrumentKey, entry.Part.MusicKey)))
        {
            var ordered = duplicates.Keep == KeepWhichCopies.Last ? group.Reverse().ToList() : group.ToList();
            var written = ordered.Where(entry => IsWritten(entry.Part)).ToList();
            var (instrument, music) = group.Key;
            string listedFile = register.EarlierRunFile(instrument, music);
            bool WroteListedFile((FileReport Report, PartReport Part) entry) => entry.Part.Outputs
                .Where(output => !PartWriter.IsSkippedOutputText(output))
                .Any(output => Path.GetFullPath(output).Equals(listedFile, StringComparison.OrdinalIgnoreCase));
            string? OwnerBefore((FileReport Report, PartReport Part) entry) =>
                register.EarlierRunOwner(instrument, music, entry.Report, Describe(entry));
            // The list may name a part this run wrote itself, or its file: then no earlier run has the music, and every part counts.
            string? listedPart = written.Select(OwnerBefore).FirstOrDefault(owner => owner != null);
            bool isListedPartOfThisRun = written.Any(entry =>
                WroteListedFile(entry) || Describe(entry).Equals(listedPart, StringComparison.OrdinalIgnoreCase));
            // The part that wrote the listed file has taken it over, so it comes first and is never deleted.
            var kept = written.Where(entry => isListedPartOfThisRun || OwnerBefore(entry) == null)
                .OrderByDescending(WroteListedFile)
                .Take(duplicates.CopiesToKeep)
                .ToList();
            // Remove = Off: the other parts of a kept part's song and track stay too.
            kept.AddRange(written
                .Where(entry => !kept.Contains(entry) && kept.Any(keeper => register.IsRepeatThatStays(Describe(keeper), Describe(entry))))
                .ToList());
            string? earlierRun = kept.Count == 0 && written.Count > 0 ? OwnerBefore(written[0]) : null;
            string? original = earlierRun ?? (kept.Count > 0 ? Describe(kept[0]) : null);
            if (original == null)
            {
                continue;
            }

            string savedAs = earlierRun != null
                ? register.EarlierRunFileName(group.Key.InstrumentKey, group.Key.MusicKey)
                : FirstSavedFileName(kept[0].Part);
            foreach (var (report, part) in ordered.Where(entry => !kept.Contains(entry)))
            {
                bool wasWritten = IsWritten(part);
                bool isPlanned = earlierRun == null && kept[0].Part.Status == FileStatus.Pending;
                SkipAsSamePart(part, original, savedAs, previewOnly, isPlanned);
                if (wasWritten && part.SheetsMissing == 0)
                {
                    takenFromSongPdf[report] = takenFromSongPdf.GetValueOrDefault(report) + 1;
                }

                if (wasWritten)
                {
                    log.Write($"Skipped: {PartRegister.Describe(report.RelativePath, part.Group, part.PartNumber)} — {part.Reason}");
                }
            }
        }

        foreach (var report in reports)
        {
            NameKeptParts(report);
        }

        NameKeptSongs(reports, log, earlierSongs);

        foreach (var report in reports.Where(HasNoWrittenPartLeft))
        {
            // The song was "Done" when its parts were written; now none is left, so it counts as skipped, as in a run that knew from the start.
            report.Status = FileStatus.Skipped;
            report.Reason = report.Parts.Select(part => part.Reason).FirstOrDefault(reason => reason.Length > 0) ?? "";
            // The song's own PDF holds the parts that were removed, so with no part left it goes too.
            if (!previewOnly && Path.IsPathRooted(report.SongSheet))
            {
                RemoveLeftOutFile(report.SongSheet, report.Warnings);
            }

            report.SongSheet = "";
            log.Write($"Skipped: {report.RelativePath} — {report.Reason}");
        }

        if (!previewOnly)
        {
            NoteExtraSongPdfPages(takenFromSongPdf);
        }
    }

    /// <summary>The song PDF was made before all songs were compared; a song that keeps it says how many of its parts have no file.</summary>
    private static void NoteExtraSongPdfPages(Dictionary<FileReport, int> takenFromSongPdf)
    {
        foreach (var (report, count) in takenFromSongPdf.Where(entry => Path.IsPathRooted(entry.Key.SongSheet) && entry.Key.Parts.Any(IsWritten)))
        {
            string parts = count == 1 ? "1 part in the song PDF has no file of its own" : $"{count} parts in the song PDF have no files of their own";
            report.Warnings.Add($"{parts}, {InformationNote.SavedWithAnotherPart}");
        }
    }

    /// <summary>
    /// Songs skipped as the same music as another song say where that music is saved. This is settled only now, because the
    /// check above may have removed files of the original; the songs' log lines are written here.
    /// </summary>
    public static void NameKeptSongs(FileReport[] reports, RunLog log, IReadOnlyList<FileReport>? earlierSongs = null)
    {
        var songs = reports.Concat(SavedEarlierSongs(reports, earlierSongs)).ToList();
        foreach (var report in reports.Where(IsLeftOutBeforeWriting))
        {
            var original = songs.FirstOrDefault(other => other.RelativePath == report.SameMusicAs);
            report.Reason = original == null
                ? SameMusicReason(report.SameMusicAs, "")
                : SameMusicReason(report.SameMusicAs, SavedAsText(original), IsOnlyPlanned(original));
            log.Write($"Skipped: {report.RelativePath} — {report.Reason}");
        }
    }

    private static bool HasNoWrittenPartLeft(FileReport report) =>
        report.Status == FileStatus.Success && report.Parts.Count > 0 && !report.Parts.Any(IsWritten);

    /// <summary>A part this run wrote (or, in Preview, would write).</summary>
    internal static bool IsWritten(PartReport part) => part.Status is FileStatus.Success or FileStatus.Pending;

    private static string Describe((FileReport Report, PartReport Part) entry) =>
        PartRegister.Describe(entry.Report.RelativePath, entry.Part.Group, entry.Part.PartNumber);

    private static void SkipAsSamePart(PartReport part, string original, string savedAs, bool previewOnly, bool isPlanned)
    {
        if (!previewOnly)
        {
            foreach (string output in part.Outputs)
            {
                RemoveLeftOutFile(output, part.Warnings);
            }
        }

        part.Outputs.Clear();
        part.Status = FileStatus.Skipped;
        part.SkippedAcrossSongs = true;
        part.SameAs = original;
        part.Reason = SameMusicReason(original, savedAs, isPlanned);
    }

    /// <summary>A file that cannot be deleted (open in another program, read-only) stays, and the row says so.</summary>
    private static void RemoveLeftOutFile(string path, List<string> warnings)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            warnings.Add($"A repeat could not be removed, so it stays: {path} ({ErrorText.Reason(error, ErrorText.TryAgainOrChooseFolder)})");
        }
    }

    /// <summary>The name of the part's first file that was really written (not a "exists, skipped" entry), or "".</summary>
    private static string FirstSavedFileName(PartReport part) => Path.GetFileName(FirstSavedFile(part)) ?? "";

    /// <summary>The path of the part's first file that was really written, or null.</summary>
    internal static string? FirstSavedFile(PartReport part) => part.Outputs.FirstOrDefault(output => !PartWriter.IsSkippedOutputText(output));

    /// <summary>True when both files can be read and their music (every note, tempo and time signature) is the same.</summary>
    public static bool IsSameMusic(string firstPath, string secondPath)
    {
        string? firstText = MusicTextOrNull(firstPath);
        return firstText != null && firstText == MusicTextOrNull(secondPath);
    }

    private static string? MusicTextOrNull(string path)
    {
        try
        {
            var score = SongProcessor.ReadScore(ScoreReader.ReadSongFile(path), [], out _);
            return SongFacts.FingerprintText(score);
        }
        catch (Exception)
        {
            // A file that cannot be read again is never called the same as another.
            return null;
        }
    }
}
