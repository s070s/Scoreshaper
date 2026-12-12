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

    private static int MovedPitch(int pitch, int semitones, RollScale? scaleLock)
    {
        if (scaleLock is null)
        {
            return pitch + semitones;
        }

        return Math.Abs(semitones) == 1 ? scaleLock.Step(pitch, semitones) : scaleLock.Nearest(pitch + semitones);
    }
}
