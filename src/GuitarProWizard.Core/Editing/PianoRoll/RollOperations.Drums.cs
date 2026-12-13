using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>The drum operation of the roll that needs no selection: Fill a drum row every N steps (FR-R08).</summary>
public static partial class RollOperations
{
    /// <summary>The fewest and most grid steps between two hits of Fill a drum row.</summary>
    public const int FewestFillSteps = 1;
    public const int MostFillSteps = 64;

    /// <summary>
    /// Fill a drum row every N steps (FR-R08): a hit of one grid step on the drum in every N-th grid step of each bar (counted from the bar's start, so the
    /// hits stay on the beat), in the time selection, or in the whole song when none is chosen. A step that has a hit on that drum already is left as it
    /// is. Refused on a track that is not a drum view, on a drum the track's kit lacks, and when every step already has its hit.
    /// </summary>
    public static RollOperationResult FillDrumRow(
        Score score, RollModel model, int sound, int everySteps, int stepTicks, RollTimeRange? timeSelection, bool tripletGrid = false)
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
        var hits = HitsToFill(model, sound, everySteps, stepTicks, range);
        if (hits.Count == 0)
        {
            string where = range is null ? "in the song" : "in the time selection";
            return RollOperationResult.Refused($"Nothing to fill. Every {everySteps} steps {where} already has a {RollDrumRows.NameOf(sound).ToLowerInvariant()}.");
        }

        var nothingChosen = new ChosenNotes([], new SkipReport(), "");
        return RollOperationSupport.Make(model, nothingChosen, [], hits, "Fill drum row", stepTicks, tripletGrid);
    }

    /// <summary>The new hits: every N-th grid step of each bar that lies in the range (the whole song when null) and has no hit on the drum yet.</summary>
    private static List<RollNoteChange> HitsToFill(RollModel model, int sound, int everySteps, int stepTicks, RollTimeRange? range)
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
                if (!isInRange || HasHitOn(model, sound, tick))
                {
                    continue;
                }

                // The last step of a bar can be shorter than the grid step (a 7/8 bar on a quarter grid); a hit never crosses the bar line.
                int length = (int)Math.Min(stepTicks, time.BarEnd(bar) - tick);
                hits.Add(new RollNoteChange(tick, length, length, sound));
            }
        }

        return hits;
    }

    private static bool HasHitOn(RollModel model, int sound, long tick) =>
        model.NotesIn(tick, tick + 1, sound, sound).Any(note => !note.IsFaint && (note.Start == tick || note.WrittenStart == tick));
}
