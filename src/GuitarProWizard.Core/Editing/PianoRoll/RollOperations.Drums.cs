using System.Globalization;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>The drum operation of the roll that needs no selection: Fill drum row (FR-R08).</summary>
public static partial class RollOperations
{
    /// <summary>The fewest and most grid steps between two hits of Fill a drum row.</summary>
    public const int FewestFillSteps = 1;
    public const int MostFillSteps = 64;

    /// <summary>The refusal and the preview of Fill drum row when the chosen time holds none of the steps to fill.</summary>
    public const string NoStepToFill = "No step to fill lies in the time selection: the steps are counted from the start of the bar. Make the selection longer or choose a smaller number.";

    /// <summary>True when one of the steps Fill drum row would fill starts inside the range, with or without a hit there.</summary>
    public static bool HasFillStepIn(RollTimeMap time, int everySteps, double stepTicks, RollTimeRange range) =>
        FillSteps(time, everySteps, stepTicks).Any(step => range.Contains(step.Tick));

    /// <summary>"every grid step" or "every 2 grid steps": the words of Fill drum row's preview and of its refusal.</summary>
    public static string EveryGridSteps(int steps) => steps == 1 ? "every grid step" : $"every {steps.ToString(CultureInfo.InvariantCulture)} grid steps";

    /// <summary>
    /// Fill drum row (FR-R08): a hit of one grid step on the drum in every N-th grid step of each bar (counted from the bar's start, so the
    /// hits stay on the beat), in the time selection, or in the whole song when none is chosen. A step that has a hit on that drum already is left as it
    /// is. Refused on a track that is not a drum view, on a drum the track's kit lacks, and when every step already has its hit.
    /// </summary>
    public static RollOperationResult FillDrumRow(
        Score score, RollModel model, int sound, int everySteps, int stepTicks, RollTimeRange? timeSelection, GridTuplet tripletGrid = default)
    {
        var staff = score.Tracks[model.TrackIndex].Staves[model.StaffIndex];
        if (!RollDrumRows.IsDrumView(staff))
        {
            return RollOperationResult.Refused("Fill a drum row works on a drum track.");
        }

        if (stepTicks <= 0)
        {
            return RollOperationResult.Refused("Choose a grid step first.");
        }

        if (everySteps < FewestFillSteps || everySteps > MostFillSteps)
        {
            return RollOperationResult.Refused($"Fill every {FewestFillSteps} to {MostFillSteps} steps.");
        }

        if (staff.IsPercussion && DrumKit.IndexOf(staff, sound) < 0)
        {
            return RollOperationResult.Refused($"The drum kit of this track has no {DrumKit.NameOf(staff, sound).ToLowerInvariant()}.");
        }

        var range = timeSelection is { IsEmpty: false } ? timeSelection.Normalized() : null;
        double exactStepTicks = tripletGrid.ExactStepTicks(stepTicks);
        if (range is not null && !HasFillStepIn(model.Time, everySteps, exactStepTicks, range))
        {
            return RollOperationResult.Refused(NoStepToFill);
        }

        var hits = HitsToFill(model, sound, everySteps, exactStepTicks, range);
        if (hits.Count == 0)
        {
            string where = range is null ? "in the song" : "in the time selection";
            string every = EveryGridSteps(everySteps);
            return RollOperationResult.Refused($"Nothing to fill. {char.ToUpperInvariant(every[0])}{every[1..]} {where} already has {RollOperationSupport.WithArticle(DrumKit.NameOf(staff, sound).ToLowerInvariant())}.");
        }

        var nothingChosen = new ChosenNotes([], new SkipReport(), "");
        return RollOperationSupport.Make(model, nothingChosen, [], hits, "Fill drum row", stepTicks, tripletGrid);
    }

    /// <summary>The new hits: every N-th grid step of each bar that lies in the range (the whole song when null) and has no hit on the drum yet.</summary>
    private static List<RollNoteChange> HitsToFill(RollModel model, int sound, int everySteps, double stepTicks, RollTimeRange? range)
    {
        var hits = new List<RollNoteChange>();
        foreach (var (tick, nextLine) in FillSteps(model.Time, everySteps, stepTicks))
        {
            bool isInRange = range is null || range.Contains(tick);
            if (!isInRange || model.HasNoteWrittenAt(tick, sound))
            {
                continue;
            }

            int length = (int)(nextLine - tick);
            hits.Add(new RollNoteChange(tick, length, length, sound));
        }

        return hits;
    }

    /// <summary>Every N-th grid step of each bar: its start and the grid line after it.</summary>
    private static IEnumerable<(long Tick, long NextLine)> FillSteps(RollTimeMap time, int everySteps, double stepTicks)
    {
        for (int bar = 0; bar < time.BarCount; bar++)
        {
            var steps = time.GridSteps(bar, stepTicks).ToList();
            // A pickup gets the hits a full bar has at its end, so the steps are counted from where the full bar would start.
            int stepsBefore = time.StepsBeforeBar(bar, stepTicks);
            int first = (everySteps - (stepsBefore % everySteps)) % everySteps;
            for (int index = first; index < steps.Count; index += everySteps)
            {
                // The last step of a bar can be shorter than the grid step (a 7/8 bar on a quarter grid); a hit never crosses the bar line.
                long nextLine = index + 1 < steps.Count ? steps[index + 1] : time.BarEnd(bar);
                yield return (steps[index], nextLine);
            }
        }
    }
}
