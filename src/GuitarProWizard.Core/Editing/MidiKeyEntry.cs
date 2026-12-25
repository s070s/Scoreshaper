using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Step entry from a MIDI keyboard in the score: the keys held together (one chord, as <see cref="RollMidiStepEntry"/> collects them) become the notes of the cursor's
/// beat, with the length of the length box as a typed note has it, and the cursor moves on. The keys are General MIDI drum sounds on a drum track. Like typing, entering
/// ends the selection and is one undo step. The rules of the notes are <see cref="EnterPlayedKeysCommand"/>; a refusal says why in a plain sentence and the song stays as it was.
/// A take recorded in the score (Play menu, Record) is written by the roll's <see cref="RollRecordTakeCommand"/>; <see cref="TargetFor"/> says where it goes.
/// </summary>
public static class MidiKeyEntry
{
    /// <summary>Enters the chord at the cursor; a refusal names the keys that cannot be played.</summary>
    public static EditResult EnterChord(EditorScreen screen, IReadOnlyList<PlayedKey> keys)
    {
        screen.Selection.Clear();
        return screen.Finish(screen.Entry.EnterPlayed(position => new EnterPlayedKeysCommand(position, keys)));
    }

    /// <summary>
    /// Where a take recorded in the score goes: the track the cursor is in (the active track), the active voice of the staff the cursor is in, and the grid of the take is the step of the
    /// length box, the length a typed note would get. The take replaces the notes of that track and voice in the time it recorded, as the roll's take does.
    /// </summary>
    public static RollRecordingTarget TargetFor(EditorScreen screen)
    {
        var cursor = screen.Cursor;
        return new RollRecordingTarget(cursor.Track, cursor.StaffIndex, cursor.ActiveVoice, RollChoices.PencilTicks(screen.Entry.Length), default, screen.Score.Tracks[cursor.Track]);
    }
}
