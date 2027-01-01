using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Batch;

/// <summary>
/// Watch folder: a changed song writes over its own untouched files, never over a file the reports cannot vouch for.
/// </summary>
public sealed partial class BatchProcessor
{
    private sealed partial class BatchRun
    {
        /// <summary>What the reports of the save folder said before this run wrote anything.</summary>
        private SavedResults? earlierResults;
        private EarlierSongNames? earlierNames;
        private Lazy<PartMidiTwins>? partMidiTwins;
        private readonly Dictionary<string, HashSet<string>> ownFilesBefore = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<string>> changedFilesBefore = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Looked up before the songs run in parallel, and before any file is written over.</summary>
        private void FindOwnFiles()
        {
            if (watchSession == null || earlierResults == null)
            {
                return;
            }

            foreach (string song in reports.Select(report => report.RelativePath))
            {
                var own = earlierResults.OwnFiles(settings.Input.InputFolder, song);
                ownFilesBefore[song] = own;
                changedFilesBefore[song] = earlierResults.ChangedFiles(settings.Input.InputFolder, song);
                watchSession.Remember(song, own);
            }
        }

        private HashSet<string>? OwnFilesOf(string song) => ownFilesBefore.GetValueOrDefault(song);

        private List<string> ChangedFilesOf(string song) => changedFilesBefore.GetValueOrDefault(song) ?? [];

        /// <summary>Only a watch batch asks: a run the musician starts does what "If file exists" says.</summary>
        private Func<string, bool>? IsUsersFile() => watchSession == null || earlierResults == null ? null : earlierResults.IsUsersOwn;

        /// <summary>Asks the reports (and a watch session) whether a file was made from another song than this one.</summary>
        private Func<string, bool>? IsOtherSongsFile(string song) => earlierResults == null
            ? null
            : path => earlierResults.IsOfAnotherSong(path, settings.Input.InputFolder, song) || IsRememberedForAnotherSong(path, song);

        /// <summary>A watch session also knows which song made a file when no report names it (a report that could not be saved or is gone).</summary>
        private bool IsRememberedForAnotherSong(string path, string song)
        {
            if (watchSession == null || watchSession.OwnedBy(song)?.Contains(path) == true || !File.Exists(path))
            {
                return false;
            }

            return watchSession.SongsForComparison.Any(other => !other.RelativePath.Equals(song, StringComparison.OrdinalIgnoreCase)
                && watchSession.OwnedBy(other.RelativePath)?.Contains(path) == true
                && File.Exists(Path.Combine(settings.Input.InputFolder, other.RelativePath)));
        }

        /// <summary>The files this song's watch batch did not write because they are the user's own; none in other runs.</summary>
        private List<string> UsersFilesLeftAlone(FileReport report)
        {
            var isUsersFile = IsUsersFile();
            if (isUsersFile == null)
            {
                return [];
            }

            var leftAlone = report.Parts.SelectMany(part => part.ExistingFiles).ToList();
            if (report.PlannedSongSheet.Length > 0 && report.SongSheet == PartWriter.SkippedOutputText(report.PlannedSongSheet))
            {
                leftAlone.Add(report.PlannedSongSheet);
            }

            return leftAlone.Where(isUsersFile).ToList();
        }

        private void SayWhichFilesAreKept(FileReport report)
        {
            var kept = UsersFilesLeftAlone(report)
                .Union(ChangedFilesOf(report.RelativePath), StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (kept.Count > 0)
            {
                report.Warnings.Add($"Not made by ScoreShaper, or changed since, so kept: {string.Join(" | ", kept)}");
            }
        }
    }
}
