using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Batch;

/// <summary>
/// The library checks of a run (spec "Library"): exact copies before songs are processed, and songs (or, with
/// "Also across songs", parts) with the same music after. The first file in path order is kept as the original.
/// </summary>
public static class LibraryChecks
{
    /// <summary>
    /// Marks exact copies as skipped (and in Process moves them to the Recycle Bin when chosen). Returns the indexes of
    /// the reports that must not be processed.
    /// </summary>
    public static HashSet<int> MarkExactCopies(FileReport[] reports, CopyMode mode, bool previewOnly, RunLog log)
    {
        var skipped = new HashSet<int>();
        if (mode == CopyMode.Keep)
        {
            return skipped;
        }

        var copies = ExactCopies.Find(reports.Select(report => report.SourcePath).ToList());
        var relativeByPath = reports.ToDictionary(report => report.SourcePath, report => report.RelativePath, StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < reports.Length; index++)
        {
            var report = reports[index];
            if (!copies.TryGetValue(report.SourcePath, out string? original))
            {
                continue;
            }

            report.ExactCopyOf = relativeByPath[original];
            report.Status = FileStatus.Skipped;
            report.Reason = CopyReason(report, mode, previewOnly);
            log.Write($"Skipped: {report.RelativePath} — {report.Reason}");
            skipped.Add(index);
        }

        return skipped;
    }

    private static string CopyReason(FileReport report, CopyMode mode, bool previewOnly)
    {
        string reason = $"Exact copy of {report.ExactCopyOf}";
        if (mode != CopyMode.RecycleBin)
        {
            return reason + ".";
        }

        if (previewOnly)
        {
            return reason + "; Process moves it to the Recycle Bin.";
        }

        string problem = RecycleBin.Move(report.SourcePath);
        return problem.Length == 0
            ? reason + "; moved to the Recycle Bin."
            : $"{reason}; it could not be moved to the Recycle Bin: {problem}";
    }

    /// <summary>
    /// Finds songs whose music equals an earlier song's. Equal fingerprints are confirmed by reading both files again
    /// and comparing their full music text, so only songs that truly sound the same are marked. With skipSameMusic,
    /// such a song counts as skipped and, in Process, the files it wrote in this run are deleted. Preview never deletes:
    /// its file list only names the files Process would write, which may be older files already on disk.
    /// </summary>
    public static void MarkSameMusic(FileReport[] reports, bool skipSameMusic, bool previewOnly, RunLog log)
    {
        var groups = reports
            .Where(report => report.Facts != null && report.Facts.MusicFingerprint.Length > 0)
            .GroupBy(report => report.Facts!.MusicFingerprint)
            .Where(group => group.Count() > 1);
        foreach (var group in groups)
        {
            var ordered = group.OrderBy(report => report.RelativePath, StringComparer.OrdinalIgnoreCase).ToList();
            string? originalText = MusicTextOrNull(ordered[0].SourcePath);
            foreach (var report in ordered.Skip(1))
            {
                if (originalText == null || MusicTextOrNull(report.SourcePath) != originalText)
                {
                    continue;
                }

                report.SameMusicAs = ordered[0].RelativePath;
                if (skipSameMusic)
                {
                    SkipAsSameMusic(report, previewOnly);
                    log.Write($"Skipped: {report.RelativePath} — {report.Reason}");
                }
            }
        }
    }

    private static void SkipAsSameMusic(FileReport report, bool previewOnly)
    {
        if (!previewOnly)
        {
            // Only files this run wrote: the outputs of parts that were written successfully.
            var writtenFiles = report.Parts.Where(part => part.Status == FileStatus.Success).SelectMany(part => part.Outputs);
            foreach (string output in writtenFiles.Where(File.Exists))
            {
                File.Delete(output);
            }
        }

        report.Parts.Clear();
        report.Status = FileStatus.Skipped;
        report.Reason = $"Same music as {report.SameMusicAs}.";
    }

    /// <summary>
    /// "Also across songs": a written part with exactly the same music as a part met earlier (songs in path order, then
    /// parts in order) for the same instrument families is left out and its files are deleted. "Keep" (first or last)
    /// and "Copies to keep" choose which parts stay, like inside a song.
    /// </summary>
    public static void MarkSamePartsAcrossSongs(FileReport[] reports, DuplicateSettings duplicates, bool previewOnly, RunLog log)
    {
        var parts = reports.OrderBy(report => report.RelativePath, StringComparer.OrdinalIgnoreCase)
            .SelectMany(report => report.Parts.Select(part => (Report: report, Part: part)))
            .Where(entry => entry.Part.MusicKey.Length > 0 && entry.Part.Status is FileStatus.Success or FileStatus.Pending);
        var groups = parts.GroupBy(entry => (entry.Part.InstrumentKey, entry.Part.MusicKey))
            .Where(group => group.Count() > duplicates.CopiesToKeep);
        foreach (var group in groups)
        {
            var ordered = duplicates.Keep == KeepWhichCopies.Last ? group.Reverse().ToList() : group.ToList();
            string original = Describe(ordered[0].Report, ordered[0].Part);
            foreach (var (report, part) in ordered.Skip(duplicates.CopiesToKeep))
            {
                SkipAsSamePart(part, original, previewOnly);
                log.Write($"Skipped: {Describe(report, part)} — {part.Reason}");
            }
        }
    }

    private static string Describe(FileReport report, PartReport part)
    {
        string group = part.Group.Length > 0 ? $"{part.Group} " : "";
        return $"{report.RelativePath} · {group}Part {part.PartNumber}";
    }

    private static void SkipAsSamePart(PartReport part, string original, bool previewOnly)
    {
        if (!previewOnly)
        {
            foreach (string output in part.Outputs.Where(File.Exists))
            {
                File.Delete(output);
            }
        }

        part.Outputs.Clear();
        part.Status = FileStatus.Skipped;
        part.SameAs = original;
        part.Reason = $"Same music as {original}.";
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
