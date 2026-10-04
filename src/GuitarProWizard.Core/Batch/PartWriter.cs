using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Splitting;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Batch;

/// <summary>Pipeline steps 8–10 for one part: build, After-split track operations, validate, write safely.</summary>
public sealed class PartWriter(WizardSettings settings, ISet<string> usedPaths)
{
    /// <summary>Reason on a part whose files were already there (If a file exists = Skip).</summary>
    public const string ExistsReason = "Output files already exist.";
    /// <summary>Ending of an output entry that was not written because the file exists (If a file exists = Skip).</summary>
    private const string SkippedOutputEnding = " (exists, skipped)";
    /// <summary>Ending of a file still being written; Clean output folder removes leftovers.</summary>
    public const string TemporarySuffix = ".partial";

    public void Write(BarPool pool, TrackGroup group, PartPlan part, IReadOnlyList<string> plannedPaths, PartReport report)
    {
        var built = ScoreBuilder.Build(pool, part.Bars, group.TrackIndexes, settings.Keep, settings.Split.WriteOutRepeats);
        report.Warnings.AddRange(built.Warnings);
        var score = built.Score;
        var expected = new ExpectedContent(part.Bars.Count, group.TrackIndexes.Count, pool.CountNotes(part.Bars, group.TrackIndexes));
        bool hasAfterSplit = settings.Tracks.Operations.Any(operation => operation.When == OperationTiming.AfterSplit);
        if (hasAfterSplit)
        {
            report.Warnings.AddRange(TrackOperationRunner.Apply(score, settings.Tracks.Operations, OperationTiming.AfterSplit));
            report.Tracks = string.Join(", ", score.Tracks.Select(track => track.Name));
            // Track operations change the tracks and notes on purpose; the plan is now the changed score.
            expected = new ExpectedContent(part.Bars.Count, score.Tracks.Count, ScoreFacts.CountNotes(score));
        }

        if (settings.Run.ValidateOutputs)
        {
            string problem = OutputValidator.CheckBuiltScore(score, expected);
            if (problem.Length > 0)
            {
                Fail(report, problem);
                return;
            }
        }

        var outputExpected = new ExpectedContent(score.MasterBars.Count, score.Tracks.Count, ScoreFacts.CountNotes(score));
        bool anyWritten = false;
        var finalPaths = FileNamer.ResolveConflicts(plannedPaths, settings.Output.IfFileExists, usedPaths);
        for (int index = 0; index < plannedPaths.Count; index++)
        {
            string plannedPath = plannedPaths[index];
            string? finalPath = finalPaths[index];
            if (finalPath == null)
            {
                report.Outputs.Add(SkippedOutputText(plannedPath));
                continue;
            }

            bool isMidi = plannedPath.EndsWith(MidiWriter.Extension, StringComparison.OrdinalIgnoreCase);
            byte[] bytes = isMidi ? MidiWriter.ToBytes(score) : GuitarProWriter.ToBytes(score);
            string problem = WriteValidated(finalPath, bytes, isMidi, outputExpected);
            if (problem.Length > 0)
            {
                Fail(report, problem);
                return;
            }

            report.Outputs.Add(finalPath);
            anyWritten = true;
        }

        report.Status = anyWritten ? FileStatus.Success : FileStatus.Skipped;
        if (!anyWritten)
        {
            report.Reason = ExistsReason;
        }
    }

    public static string SkippedOutputText(string plannedPath) => Path.GetFileName(plannedPath) + SkippedOutputEnding;

    /// <summary>Writes to a temporary file, checks it, then renames: no half-written outputs.</summary>
    private string WriteValidated(string finalPath, byte[] bytes, bool isMidi, ExpectedContent expected)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);
        string temporaryPath = finalPath + TemporarySuffix;
        File.WriteAllBytes(temporaryPath, bytes);
        if (settings.Run.ValidateOutputs)
        {
            byte[] written = File.ReadAllBytes(temporaryPath);
            string problem = isMidi ? OutputValidator.CheckMidi(written) : OutputValidator.CheckGuitarPro(written, expected);
            if (problem.Length > 0)
            {
                File.Delete(temporaryPath);
                return problem;
            }
        }

        File.Move(temporaryPath, finalPath, overwrite: true);
        return "";
    }

    private static void Fail(PartReport report, string reason)
    {
        report.Status = FileStatus.Failed;
        report.Reason = reason;
        foreach (string output in report.Outputs.Where(File.Exists))
        {
            // Outputs of a failed part are invalid as a set, so the ones already written are deleted too.
            File.Delete(output);
        }

        report.Outputs.Clear();
    }
}
