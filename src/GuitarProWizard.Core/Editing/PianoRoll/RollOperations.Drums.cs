using System.Globalization;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>The drum operation of the roll that needs no selection: Fill drum row (FR-R08).</summary>
public static partial class RollOperations
{
    /// <summary>The fewest and most grid steps between two hits of Fill a drum row.</summary>
    public const int FewestFillSteps = 1;
    public const int MostFillSteps = 64;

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
            return RollOperationResult.Refused($"The drum kit of this track has no {RollDrumRows.NameOf(sound).ToLowerInvariant()}.");
        }

        var range = timeSelection is { IsEmpty: false } ? timeSelection.Normalized() : null;
        var hits = HitsToFill(model, sound, everySteps, tripletGrid.ExactStepTicks(stepTicks), range);
        if (hits.Count == 0)
        {
            string where = range is null ? "in the song" : "in the time selection";
            string every = EveryGridSteps(everySteps);
            return RollOperationResult.Refused($"Nothing to fill. {char.ToUpperInvariant(every[0])}{every[1..]} {where} already has {RollOperationSupport.WithArticle(RollDrumRows.NameOf(sound).ToLowerInvariant())}.");
        }

        var nothingChosen = new ChosenNotes([], new SkipReport(), "");
        return RollOperationSupport.Make(model, nothingChosen, [], hits, "Fill drum row", stepTicks, tripletGrid);
    }

    /// <summary>The new hits: every N-th grid step of each bar that lies in the range (the whole song when null) and has no hit on the drum yet.</summary>
    private static List<RollNoteChange> HitsToFill(RollModel model, int sound, int everySteps, double stepTicks, RollTimeRange? range)
    {
        var time = model.Time;
        var hits = new List<RollNoteChange>();
        for (int bar = 0; bar < time.BarCount; bar++)
        {
            var steps = time.GridSteps(bar, stepTicks).ToList();
            for (int index = 0; index < steps.Count; index += everySteps)
            {
                long tick = steps[index];
                bool isInRange = range is null || range.Contains(tick);
                if (!isInRange || model.HasNoteWrittenAt(tick, sound))
                {
                    continue;
                }

                // The last step of a bar can be shorter than the grid step (a 7/8 bar on a quarter grid); a hit never crosses the bar line.
                long nextLine = index + 1 < steps.Count ? steps[index + 1] : time.BarEnd(bar);
                int length = (int)(nextLine - tick);
                hits.Add(new RollNoteChange(tick, length, length, sound));
            }
        }

        return hits;
    }
}
