namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Which notes of the original (the roll's notes before the tool whose settings are open changed them) the roll shows faintly (FR-L07): the ones the
/// change moved, resized, re-pitched or removed. A note that is still the same (start, pitch and length) stays under its own solid bar.
/// </summary>
public static class RollOriginalNotes
{
    /// <summary>True when the original was read from the staff the roll shows now (a tool may have moved the Editor to another track).</summary>
    public static bool IsOnStaffOf(RollModel original, RollModel current) =>
        original.TrackIndex == current.TrackIndex && original.StaffIndex == current.StaffIndex;

    /// <summary>The notes of the original that sound in the window and have no equal note in the model as it is now.</summary>
    public static List<RollNote> Changed(RollModel original, RollModel current, long fromTick, long toTick, int lowPitch, int highPitch)
    {
        var nowKeys = current.NotesIn(fromTick, toTick, lowPitch, highPitch)
            .Where(note => !note.IsFaint)
            .Select(KeyOf)
            .ToHashSet();
        return [.. original.NotesIn(fromTick, toTick, lowPitch, highPitch).Where(note => !note.IsFaint && !nowKeys.Contains(KeyOf(note)))];
    }

    private static (long Start, int Pitch, int SoundTicks) KeyOf(RollNote note) => (note.Start, note.Pitch, note.SoundTicks);
}
