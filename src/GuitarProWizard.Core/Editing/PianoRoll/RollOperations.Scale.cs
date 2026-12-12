using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

public static partial class RollOperations
{
    /// <summary>
    /// Move the selected notes by semitones (a keyboard move). With Scale Lock (<paramref name="scaleLock"/>) one semitone up or down goes to the
    /// next scale note (FR-I03), and a bigger move or a chord out of the scale puts each note on its nearest scale note (GL40). Not on a drum track.
    /// </summary>
    public static RollOperationResult Transpose(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, int semitones, RollScale? scaleLock = null)
    {
        if (semitones == 0)
        {
            return RollOperationResult.Refused("Choose how far to move the notes.");
        }

        var chosen = RollOperationSupport.Choose(score, selection, model, (beat, note) => ReasonNotToSetPitch(beat, note, MovedPitch(note.Pitch, semitones, scaleLock)));
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        var outside = chosen.Notes.FirstOrDefault(note => MovedPitch(note.Pitch, semitones, scaleLock) is < 0 or > HighestPitch);
        if (outside is not null)
        {
            return RollOperationResult.Refused($"A note would leave the range of pitches (0 to {HighestPitch}), so nothing was changed.");
        }

        var changing = chosen.Notes.Where(note => MovedPitch(note.Pitch, semitones, scaleLock) != note.Pitch).ToList();
        if (changing.Count == 0)
        {
            return RollOperationResult.Refused("The notes cannot move that way.");
        }

        var removals = changing.Select(note => note.Item).ToList();
        var changes = changing
            .Select(note => new RollNoteChange(note.Start, note.WrittenTicks, note.SoundTicks, MovedPitch(note.Pitch, semitones, scaleLock), note.Item, WrittenStart: note.WrittenStart))
            .ToList();
        return RollOperationSupport.Make(model, chosen, removals, changes, "Move notes");
    }

    /// <summary>
    /// Flip upside down (FR-E18): the selected notes' pitches are mirrored around the middle of the selection (the lowest plus the highest, halved), so the
    /// lowest note becomes the highest. A string keeps its note when the new pitch fits on it, else the fret choice picks the nearest fret. Not on a drum track.
    /// </summary>
    public static RollOperationResult FlipUpsideDown(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection)
    {
        var selected = RollOperationSupport.SelectedNotes(score, model, selection);
        if (selected.Count == 0)
        {
            return RollOperationResult.Refused(RollOperationSupport.NoneSelected);
        }

        int mirrorSum = selected.Min(note => note.Pitch) + selected.Max(note => note.Pitch);
        var chosen = RollOperationSupport.Choose(score, selection, model, (beat, note) => ReasonNotToSetPitch(beat, note, mirrorSum - note.Pitch));
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        var changing = chosen.Notes.Where(note => mirrorSum - note.Pitch != note.Pitch).ToList();
        if (changing.Count == 0)
        {
            return RollOperationResult.Refused("Nothing to flip. The selected notes are all on the middle pitch; select notes of different pitches.");
        }

        var removals = changing.Select(note => note.Item).ToList();
        var changes = changing
            .Select(note => new RollNoteChange(note.Start, note.WrittenTicks, note.SoundTicks, mirrorSum - note.Pitch, note.Item, FlippedString(note, mirrorSum - note.Pitch, changing), WrittenStart: note.WrittenStart))
            .ToList();
        return RollOperationSupport.Make(model, chosen, removals, changes, "Flip upside down");
    }

    /// <summary>
    /// Stretch with the selection box (FR-D10): the selected notes are moved so the box they fill becomes <paramref name="target"/>; every start, length and pitch
    /// keeps its place between the box's edges (the edges that did not move hold their notes). A string keeps its note when the new pitch fits on it, else the
    /// fret choice picks the nearest fret. Not on a drum track. Refused when a note would leave the song or the range of pitches.
    /// </summary>
    public static RollOperationResult StretchBox(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, RollNoteBox target)
    {
        var from = RollNoteBox.Of(RollOperationSupport.SelectedNotes(score, model, selection));
        if (from is null)
        {
            return RollOperationResult.Refused(RollOperationSupport.NoneSelected);
        }

        if (from == target)
        {
            return RollOperationResult.Refused("The box is the same, so nothing was stretched.");
        }

        var map = new RollBoxMap(from, target);
        var chosen = RollOperationSupport.Choose(score, selection, model, (beat, note) => ReasonNotToStretch(beat, note, map.Pitch(note.Pitch)));
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        var changes = chosen.Notes.Select(note => StretchedBoxNote(note, map, chosen.Notes)).ToList();
        if (changes.Any(change => change.Pitch is < 0 or > HighestPitch))
        {
            return RollOperationResult.Refused($"A note would leave the range of pitches (0 to {HighestPitch}), so nothing was changed.");
        }

        if (changes.Min(change => change.Start) < model.Time.BarStart(0))
        {
            return RollOperationResult.Refused("A note would move before the beginning of the song, so nothing was changed.");
        }

        long end = changes.Max(change => change.Start + RollOperationSupport.ReachTicks(change.WrittenTicks, change.SoundTicks));
        if (end > model.Time.SongEnd)
        {
            return RollOperationResult.Refused(RollOperationSupport.PastSongEnd(model, end));
        }

        return RollOperationSupport.Make(model, chosen, chosen.Notes.Select(note => note.Item).ToList(), changes, "Stretch notes");
    }

    /// <summary>A drum staff cannot stretch (FR-D10); a note whose pitch stays is not held back by the pitch rules (a harmonic can be stretched in time).</summary>
    private static SkipReason? ReasonNotToStretch(Beat beat, RollNote note, int newPitch) =>
        newPitch == note.Pitch && !beat.Voice.Bar.Staff.IsPercussion ? null : ReasonNotToSetPitch(beat, note, newPitch);

    private static RollNoteChange StretchedBoxNote(RollNote note, RollBoxMap map, IReadOnlyList<RollNote> stretching)
    {
        int pitch = map.Pitch(note.Pitch);
        int writtenTicks = map.Ticks(note.WrittenTicks);
        int soundTicks = map.Ticks(note.SoundTicks);
        return new RollNoteChange(map.Tick(note.Start), writtenTicks, soundTicks, pitch, note.Item, StretchedString(note, pitch, map, stretching), WrittenStart: map.Tick(note.WrittenStart));
    }

    /// <summary>The string a stretched note keeps (null = the fret choice picks the nearest fret). One note of a chord that needs the fret choice gives it to the whole chord, so the choice can share the strings.</summary>
    private static int? StretchedString(RollNote note, int newPitch, RollBoxMap map, IReadOnlyList<RollNote> stretching)
    {
        bool isChordChosenTogether = stretching.Any(other => other.WrittenStart == note.WrittenStart && RollGestures.StringFor(other, map.Pitch(other.Pitch)) is null);
        return isChordChosenTogether ? null : RollGestures.StringFor(note, newPitch);
    }

    /// <summary>
    /// The string a flipped note keeps (null = the fret choice picks the nearest fret). When one note of a chord needs the fret choice, every note of that chord
    /// gets it, so the choice can share the strings among them (two notes that swap pitches would otherwise want the same string).
    /// </summary>
    private static int? FlippedString(RollNote note, int newPitch, List<RollNote> flipping)
    {
        int mirrorSum = note.Pitch + newPitch;
        bool isChordChosenTogether = flipping.Any(other => other.WrittenStart == note.WrittenStart && RollGestures.StringFor(other, mirrorSum - other.Pitch) is null);
        return isChordChosenTogether ? null : RollGestures.StringFor(note, newPitch);
    }

    private static int MovedPitch(int pitch, int semitones, RollScale? scaleLock)
    {
        if (scaleLock is null)
        {
            return pitch + semitones;
        }

        return Math.Abs(semitones) == 1 ? scaleLock.Step(pitch, semitones) : scaleLock.Nearest(pitch + semitones);
    }
}
