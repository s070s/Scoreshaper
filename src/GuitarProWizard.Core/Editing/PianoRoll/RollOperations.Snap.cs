using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

public static partial class RollOperations
{
    private const int MaxSnapSearchDistance = 12;

    /// <summary>
    /// Snap to scale (FR-I09): each of the given notes that is outside the lit scale goes to its nearest scale note (the same rule as Scale lock, GL39), as one undo step.
    /// A note keeps its string when the new pitch is a fret of it, else the fret choice picks the nearest fret. Notes that are already in the scale are left alone.
    /// Not on a drum track.
    /// </summary>
    public static RollOperationResult SnapToScale(Score score, RollModel model, IReadOnlyCollection<SelectedItem> items, RollScaleView scaleView)
    {
        var wanted = items.ToHashSet();
        var staff = score.Tracks[model.TrackIndex].Staves[model.StaffIndex];
        // Two notes of one pitch in a chord share their item, and the same pitch: one entry for both.
        var snapPitches = new Dictionary<SelectedItem, int>();
        foreach (var outside in RollOutOfScale.Find(model, scaleView).Where(outside => wanted.Contains(outside.Note.Item)))
        {
            snapPitches[outside.Note.Item] = PlayableSnapPitch(outside, staff);
        }
        if (snapPitches.Count == 0)
        {
            return RollOperationResult.Refused("No note is outside the scale, so nothing was changed.");
        }

        var chosen = RollOperationSupport.Choose(score, [.. snapPitches.Keys], model, (beat, note) => ReasonNotToSetPitch(beat, note, snapPitches[note.Item]) ?? ReasonNoFreeString(beat, note, snapPitches[note.Item], staff));
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        var removals = chosen.Notes.Select(note => note.Item).ToList();
        var changes = chosen.Notes
            .Select(note => new RollNoteChange(note.Start, note.WrittenTicks, note.SoundTicks, snapPitches[note.Item], note.Item, SnappedString(note, chosen.Notes, snapPitches, staff), WrittenStart: note.WrittenStart))
            .ToList();
        return RollOperationSupport.Make(model, chosen, removals, changes, "Snap notes to the scale");
    }

    /// <summary>
    /// The scale note a note snaps to: the nearest one, or when the staff has no string and fret for it (a note near the end of the neck, or a capo) the nearest scale note
    /// the staff can play, so one unplayable note does not stop the whole snap.
    /// </summary>
    private static int PlayableSnapPitch(OutOfScaleNote outside, Staff staff)
    {
        if (!staff.IsStringed || GeneratorSpan.IsPlayable(staff, outside.SnapPitch))
        {
            return outside.SnapPitch;
        }

        for (int distance = 1; distance <= MaxSnapSearchDistance; distance++)
        {
            foreach (int pitch in new[] { outside.Note.Pitch + distance, outside.Note.Pitch - distance })
            {
                if (outside.Scale.Contains(pitch) && GeneratorSpan.IsPlayable(staff, pitch))
                {
                    return pitch;
                }
            }
        }

        return outside.SnapPitch;
    }

    /// <summary>A note that has to leave its string is skipped (and reported) when the other notes of its chord leave it no string to play the new pitch on.</summary>
    private static SkipReason? ReasonNoFreeString(Beat beat, RollNote note, int pitch, Staff staff)
    {
        if (!staff.IsStringed || KeepsString(note, pitch, staff))
        {
            return null;
        }

        var takenStrings = beat.Notes.Where(other => Selection.NoteKey(other) != note.NoteKey).Select(other => (int)other.String).ToHashSet();
        return StaffPitch.ChooseStrings(staff, [pitch], takenStrings, 0)[0] is null ? SkipReason.NoPlayablePlace : null;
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
    /// The string a snapped note keeps (null = the fret choice picks the nearest fret): its own string while the new fret fits the staff (the capo leaves fewer frets).
    /// When one note of a chord needs the fret choice, every snapped note of that chord gets it, so the choice can share the strings among them.
    /// </summary>
    private static int? SnappedString(RollNote note, IReadOnlyList<RollNote> snapping, Dictionary<SelectedItem, int> snapPitches, Staff staff)
    {
        bool isChordChosenTogether = snapping.Any(other => other.WrittenStart == note.WrittenStart && !KeepsString(other, snapPitches[other.Item], staff));
        return isChordChosenTogether || !KeepsString(note, snapPitches[note.Item], staff) ? null : note.StringNumber;
    }

    private static bool KeepsString(RollNote note, int newPitch, Staff staff)
    {
        if (note.StringNumber is null || note.Fret is null)
        {
            return false;
        }

        int newFret = note.Fret.Value + newPitch - note.Pitch;
        return StaffPitch.FretFits(staff, newFret);
    }
}
