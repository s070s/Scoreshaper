using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Batch;

/// <summary>What the file that stays takes over from an exact copy that went to the Recycle Bin.</summary>
public sealed partial class BatchProcessor
{
    /// <summary>The note on the row of a file that stays and has other parts or colours than its moved copy had.</summary>
    public const string CopyHadItsOwnText = "The copy had its own parts or colours; restore it from the Recycle Bin to see them.";

    private sealed partial class BatchRun
    {
        private readonly List<MovedCopy> copiesWithOtherThings = [];
        private readonly List<KeyChoice> carriedKeys = [];

        /// <summary>Runs before the songs are processed, so this same run already has the key of a moved copy.</summary>
        private void CarryFromMovedCopies(List<MovedCopy> movedCopies)
        {
            foreach (var copy in movedCopies)
            {
                if (songStores?.Carry(copy.Report.SourcePath, copy.KeptPath) == true)
                {
                    copiesWithOtherThings.Add(copy);
                }

                CarryKey(copy);
            }
        }

        private void CarryKey(MovedCopy copy)
        {
            string keptName = Path.GetRelativePath(settings.Input.InputFolder, copy.KeptPath);
            if (CurrentChoice(keptName, copy.KeptPath) != null)
            {
                return;
            }

            // The copy is gone, so its choice is checked against the file that stays, which has the same bytes.
            var copied = CurrentChoice(copy.Report.RelativePath, copy.KeptPath);
            if (copied == null)
            {
                return;
            }

            var carried = new KeyChoice { File = keptName, Key = copied.Key, Stamp = KeyChoice.StampOf(copy.KeptPath) };
            settings.Input.KeyChoices.RemoveAll(choice => choice.File.Equals(keptName, StringComparison.OrdinalIgnoreCase));
            settings.Input.KeyChoices.Add(carried);
            carriedKeys.Add(carried);
        }

        private KeyChoice? CurrentChoice(string relativePath, string songPath)
        {
            var choice = settings.Input.KeyChoices.FirstOrDefault(
                candidate => candidate.File.Equals(relativePath, StringComparison.OrdinalIgnoreCase));
            return choice != null && choice.IsCurrentFor(songPath) ? choice : null;
        }

        /// <summary>After the songs are processed. A watch batch may not hold the file that stays: the copy's own row then says it.</summary>
        private void RemarkCopiesWithOtherThings()
        {
            foreach (var copy in copiesWithOtherThings)
            {
                var row = reports.FirstOrDefault(report => report.SourcePath.Equals(copy.KeptPath, StringComparison.OrdinalIgnoreCase))
                    ?? copy.Report;
                if (!row.Warnings.Contains(CopyHadItsOwnText))
                {
                    row.Warnings.Add(CopyHadItsOwnText);
                }
            }
        }
    }
}
