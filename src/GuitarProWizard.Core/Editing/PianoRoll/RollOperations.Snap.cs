using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

public static partial class RollOperations
{
    /// <summary>
    /// Snap to scale (FR-I09): each of the given notes that is outside the lit scale goes to its nearest scale note (the same rule as Scale lock, GL39), as one undo step.
    /// A note keeps its string when the new pitch is a fret of it, else the fret choice picks the nearest fret. Notes that are already in the scale are left alone.
    /// Not on a drum track.
    /// </summary>
    public static RollOperationResult SnapToScale(Score score, RollModel model, IReadOnlyCollection<SelectedItem> items, RollScaleView scaleView)
    {
        var wanted = items.ToHashSet();
        var snapPitches = RollOutOfScale.Find(model, scaleView)
            .Where(outside => wanted.Contains(outside.Note.Item))
            .ToDictionary(outside => outside.Note.Item, outside => outside.SnapPitch);
        if (snapPitches.Count == 0)
        {
            return RollOperationResult.Refused("No note is outside the scale, so nothing was changed.");
        }

        var chosen = RollOperationSupport.Choose(score, [.. snapPitches.Keys], model, (beat, note) => ReasonNotToSetPitch(beat, note, snapPitches[note.Item]));
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        var removals = chosen.Notes.Select(note => note.Item).ToList();
        var changes = chosen.Notes
            .Select(note => new RollNoteChange(note.Start, note.WrittenTicks, note.SoundTicks, snapPitches[note.Item], note.Item, SnappedString(note, chosen.Notes, snapPitches), WrittenStart: note.WrittenStart))
            .ToList();
        return RollOperationSupport.Make(model, chosen, removals, changes, "Snap notes to the scale");
    }

    /// <summary>
    /// Delete off-scale notes (FR-I09): each of the given notes that is outside the lit scale is removed, as one undo step. Notes that are already in the scale are left alone.
    /// </summary>
    public static RollOperationResult DeleteOutOfScale(Score score, RollModel model, IReadOnlyCollection<SelectedItem> items, RollScaleView scaleView)
    {
        var wanted = items.ToHashSet();
        var outsideItems = RollOutOfScale.Find(model, scaleView)
            .Where(outside => wanted.Contains(outside.Note.Item))
            .Select(outside => outside.Note.Item)
            .ToList();
        if (outsideItems.Count == 0)
        {
            return RollOperationResult.Refused("No note is outside the scale, so nothing was deleted.");
        }

        var chosen = RollOperationSupport.Choose(score, outsideItems, model);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        return RollOperationSupport.Make(model, chosen, [.. chosen.Notes.Select(note => note.Item)], [], "Delete notes outside the scale");
    }

    /// <summary>
    /// The string a snapped note keeps (null = the fret choice picks the nearest fret). When one note of a chord needs the fret choice, every snapped note of that
    /// chord gets it, so the choice can share the strings among them.
    /// </summary>
    private static int? SnappedString(RollNote note, IReadOnlyList<RollNote> snapping, Dictionary<SelectedItem, int> snapPitches)
    {
        bool isChordChosenTogether = snapping.Any(other => other.WrittenStart == note.WrittenStart && RollGestures.StringFor(other, snapPitches[other.Item]) is null);
        return isChordChosenTogether ? null : RollGestures.StringFor(note, snapPitches[note.Item]);
    }
}
