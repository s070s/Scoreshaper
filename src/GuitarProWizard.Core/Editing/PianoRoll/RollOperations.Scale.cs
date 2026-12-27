using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

public static partial class RollOperations
{
    /// <summary>
    /// Move the selected notes by semitones (a keyboard move). With Scale lock (<paramref name="scaleLock"/>) one semitone up or down goes to the
    /// next scale note (FR-I03), and a bigger move or a chord out of the scale puts each note on its nearest scale note (GL40). Not on a drum track.
    /// </summary>
    public static RollOperationResult Transpose(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, int semitones, RollScale? scaleLock = null)
    {
        if (semitones == 0)
        {
            return RollOperationResult.Refused("Choose how far to move the notes.");
        }

        var chosen = RollOperationSupport.Choose(score, selection, model, (beat, note) => note.IsMuted ? null : ReasonNotToSetPitch(beat, note, MovedPitch(note.Pitch, semitones, scaleLock)), keepsTupletNotes: true);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        if (chosen.Notes.All(note => note.IsMuted))
        {
            return RollOperationResult.Refused(MovePlanner.DeadNotesSentence);
        }

        int NewPitch(RollNote note) => note.IsMuted ? note.Pitch : MovedPitch(note.Pitch, semitones, scaleLock);
        var outside = chosen.Notes.FirstOrDefault(note => NewPitch(note) is < 0 or > HighestPitch);
        if (outside is not null)
        {
            return RollOperationResult.Refused($"A note would leave the range of pitches (0 to {HighestPitch}), so nothing was changed.");
        }

        if (chosen.Notes.All(note => NewPitch(note) == note.Pitch))
        {
            return RollOperationResult.Refused("The notes cannot move that way.");
        }

        // The muted notes are written again where they are, so they stay selected with the others.
        var changing = chosen.Notes.Where(note => note.IsMuted || NewPitch(note) != note.Pitch).ToList();
        var removals = changing.Select(note => note.Item).ToList();
        var strings = RollGestures.KeptStrings([.. changing.Select(note => (note, NewPitch(note)))], model.HighestFret);
        var changes = changing
            .Select((note, index) => new RollNoteChange(note.Start, note.WrittenTicks, note.SoundTicks, NewPitch(note), note.Item, strings[index], WrittenStart: note.WrittenStart))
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

        var sounding = selected.Where(note => !note.IsMuted).ToList();
        if (sounding.Count == 0)
        {
            return RollOperationResult.Refused(MovePlanner.DeadNotesSentence);
        }

        int mirrorSum = sounding.Min(note => note.Pitch) + sounding.Max(note => note.Pitch);
        int NewPitch(RollNote note) => note.IsMuted ? note.Pitch : mirrorSum - note.Pitch;
        var chosen = RollOperationSupport.Choose(score, selection, model, (beat, note) => note.IsMuted ? null : ReasonNotToSetPitch(beat, note, NewPitch(note)), keepsTupletNotes: true);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        var changing = chosen.Notes.Where(note => note.IsMuted || NewPitch(note) != note.Pitch).ToList();
        if (changing.All(note => note.IsMuted))
        {
            return RollOperationResult.Refused("Nothing to flip. The selected notes are all on the middle pitch; select notes of different pitches.");
        }

        var removals = changing.Select(note => note.Item).ToList();
        var strings = RollGestures.KeptStrings([.. changing.Select(note => (note, NewPitch(note)))], model.HighestFret);
        var changes = changing
            .Select((note, index) => new RollNoteChange(note.Start, note.WrittenTicks, note.SoundTicks, NewPitch(note), note.Item, strings[index], WrittenStart: note.WrittenStart))
            .ToList();
        return RollOperationSupport.Make(model, chosen, removals, changes, "Flip upside down");
    }

    /// <summary>
    /// Stretch with the selection box (FR-D10): the selected notes are moved so the box they fill becomes <paramref name="target"/>; every start, length and pitch
    /// keeps its place between the box's edges (the edges that did not move hold their notes). A string keeps its note when the new pitch fits on it, else the
    /// fret choice picks the nearest fret. Not on a drum track. Refused when a note would leave the song or the range of pitches.
    /// </summary>
    public static RollOperationResult StretchBox(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, RollNoteBox target, RollScale? scaleLock = null)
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
        var chosen = RollOperationSupport.Choose(score, selection, model, (beat, note) => ReasonNotToStretch(beat, note, StretchedPitch(note, map, scaleLock)));
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        var strings = RollGestures.KeptStrings([.. chosen.Notes.Select(note => (note, StretchedPitch(note, map, scaleLock)))], model.HighestFret);
        var changes = chosen.Notes.Select((note, index) => StretchedBoxNote(note, map, StretchedPitch(note, map, scaleLock), strings[index])).ToList();
        // With Scale lock every pitch can snap back to where it was.
        if (changes.Select((change, index) => IsAsBefore(chosen.Notes[index], change)).All(isAsBefore => isAsBefore))
        {
            return RollOperationResult.Refused("The notes cannot move that way.");
        }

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

    private static bool IsAsBefore(RollNote note, RollNoteChange change) =>
        change.Pitch == note.Pitch && change.Start == note.Start && change.WrittenTicks == note.WrittenTicks && change.SoundTicks == note.SoundTicks;

    private static RollNoteChange StretchedBoxNote(RollNote note, RollBoxMap map, int pitch, int? keptString)
    {
        int writtenTicks = map.Ticks(note.WrittenTicks);
        int soundTicks = map.Ticks(note.SoundTicks);
        return new RollNoteChange(map.Tick(note.Start), writtenTicks, soundTicks, pitch, note.Item, keptString, WrittenStart: map.Tick(note.WrittenStart));
    }

    /// <summary>A muted note only moves in time. With Scale lock a note whose pitch changes goes to the nearest note of the scale.</summary>
    private static int StretchedPitch(RollNote note, RollBoxMap map, RollScale? scaleLock) =>
        note.IsMuted ? note.Pitch : RollBoxMap.Locked(note.Pitch, map.Pitch(note.Pitch), scaleLock);

    private static int MovedPitch(int pitch, int semitones, RollScale? scaleLock)
    {
        if (scaleLock is null)
        {
            return pitch + semitones;
        }

        return Math.Abs(semitones) == 1 ? scaleLock.Step(pitch, semitones) : scaleLock.Nearest(pitch + semitones);
    }
}
