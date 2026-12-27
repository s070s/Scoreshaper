using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Batch;

/// <summary>After a normal run: says which files of earlier runs are still beside the new ones. Nothing is removed.</summary>
public sealed partial class BatchProcessor
{
    private sealed partial class BatchRun
    {
        private void AddOldFileNotices(BatchResult result)
        {
            // The watch folder has its own line for old files; a catalogue writes no song files.
            if (previewOnly || watchSession != null || earlierResults == null || settings.Output.Format == OutputFormat.CatalogOnly)
            {
                return;
            }

            var plannedNow = result.Files.SelectMany(PlannedFilesOf)
                .Select(path => SavedResults.WithoutEnding(Path.GetFullPath(path)))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            int fromOtherSettings = 0;
            int fromEarlierVersion = 0;
            foreach (FileReport file in result.Files.Where(IsComparedWithEarlierRuns))
            {
                var earlier = earlierResults.EarlierFiles(settings.Input.InputFolder, file.RelativePath);
                var notPlanned = earlier.Where(old => !plannedNow.Contains(SavedResults.WithoutEnding(old.FullPath)) && !IsUnwantedSongSheet(old)).ToList();
                var otherBars = earlier.Where(old => HasOtherBars(file, old)).ToList();
                NoteOtherBars(file, otherBars);
                if (notPlanned.Count == 0 && otherBars.Count == 0)
                {
                    continue;
                }

                NameOldFiles(file, "Old files kept", notPlanned);
                NameOldFiles(file, "Files left as they were, with other bars", otherBars);
                if (notPlanned.Concat(otherBars).Any(old => old.Written == null))
                {
                    fromEarlierVersion++;
                }
                else
                {
                    fromOtherSettings++;
                }
            }

            AddOldFileCounts(result, fromOtherSettings, fromEarlierVersion);
        }

        private static IEnumerable<string> PlannedFilesOf(FileReport file) =>
            file.Parts.SelectMany(part => part.PlannedFiles).Append(file.PlannedSongSheet).Where(path => path.Length > 0);

        /// <summary>Songs written or failed. A stopped song or one left out has not said what it would write.</summary>
        private static bool IsComparedWithEarlierRuns(FileReport file)
        {
            // A song with the same music as another is named so also when it is written; only a skipped one was left out for it.
            bool leftOutAsSameMusic = file.Status == FileStatus.Skipped && file.SameMusicAs.Length > 0;
            return file.Status != FileStatus.Cancelled && !leftOutAsSameMusic
                && (file.Status == FileStatus.Failed || file.Parts.Any(part => part.PlannedFiles.Count > 0));
        }

        /// <summary>The whole song's PDF of an earlier run, when this run was not asked to make one.</summary>
        private bool IsUnwantedSongSheet(SavedFile old) =>
            !(settings.Sheets.MakeSheets && settings.Sheets.OnePdfPerSong)
                && old.Bars.Length == 0 && old.FullPath.EndsWith(SongSheetBook.NameEnding + SheetWriter.Extension, StringComparison.OrdinalIgnoreCase);

        /// <summary>A file left alone because it exists, which was written with other bars than this run's part has.</summary>
        private static bool HasOtherBars(FileReport file, SavedFile old) =>
            old.Bars.Length > 0 && file.Parts.Any(part => !ReportWriter.SameBars(old.Bars, part.OriginalBars)
                && part.ExistingFiles.Any(path => IsSameFile(path, old)));

        private static bool IsSameFile(string path, SavedFile old) => Path.GetFullPath(path).Equals(old.FullPath, StringComparison.OrdinalIgnoreCase);

        /// <summary>A part's row does not hand over a file that holds other bars than the part.</summary>
        private static void NoteOtherBars(FileReport file, List<SavedFile> otherBars)
        {
            foreach (var part in file.Parts)
            {
                part.ExistingFilesWithOtherBars.AddRange(part.ExistingFiles.Where(path => otherBars.Any(old => IsSameFile(path, old))));
            }
        }

        private static void NameOldFiles(FileReport file, string start, List<SavedFile> oldFiles)
        {
            if (oldFiles.Count > 0)
            {
                var names = oldFiles.Select(old => old.FullPath).Order(StringComparer.OrdinalIgnoreCase);
                file.Warnings.Add($"{start}: {string.Join(" | ", names)}");
            }
        }

        private static void AddOldFileCounts(BatchResult result, int fromOtherSettings, int fromEarlierVersion)
        {
            if (fromOtherSettings > 0)
            {
                result.Notices.Add($"Old files of {SongCount(fromOtherSettings)} are still in the save folder, from a run with other settings");
            }

            if (fromEarlierVersion > 0)
            {
                result.Notices.Add($"Files of {SongCount(fromEarlierVersion)} from an earlier version of ScoreShaper are still in the save folder. " +
                    "This version can cut and name parts in another way ({bpm} is now the tempo of the part), so old and new parts can be mixed. " +
                    CommandLineNotices.OldFilesAdvice.App);
            }
        }

        private static string SongCount(int songs) => songs == 1 ? "1 song" : $"{songs} songs";
    }
}
