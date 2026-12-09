namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A click on the fretboard or the keyboard: it puts a note at the cursor, or takes it away when the note is there already. A new note is entered
/// as typing enters it (<see cref="NoteEntry.EnterNote"/>), a removed one by <see cref="RemoveNoteCommand"/>; each is one undo step. Like typing, a click
/// ends the selection.
/// </summary>
public static class PaneEntry
{
    /// <summary>
    /// A click on a fretboard spot: the note on that string and fret is removed; any other click puts that fret on the string (a note on the
    /// string with another fret moves to the clicked fret).
    /// </summary>
    public static EditResult ToggleSpot(EditorScreen screen, FretSpot spot)
    {
        screen.Selection.Clear();
        var existing = screen.Cursor.CurrentBeat?.GetNoteOnString(spot.StringNumber);
        if (existing is not null && (int)existing.Fret == spot.Fret)
        {
            return screen.Apply(new RemoveNoteCommand(screen.Cursor.Position!, spot.StringNumber));
        }

        return screen.Finish(screen.Entry.EnterFret(spot.StringNumber, spot.Fret));
    }

    /// <summary>
    /// A click on a keyboard key: a note of that pitch at the cursor is removed; otherwise the pitch is entered on a free string that
    /// ScoreShaper chooses near the hand, as a typed letter does. A track without strings refuses, as typing does.
    /// </summary>
    public static EditResult TogglePitch(EditorScreen screen, int pitch)
    {
        screen.Selection.Clear();
        var existing = screen.Cursor.CurrentBeat?.Notes.FirstOrDefault(note => note.IsStringed && (int)note.RealValue == pitch);
        if (existing is not null)
        {
            return screen.Apply(new RemoveNoteCommand(screen.Cursor.Position!, (int)existing.String));
        }

        return screen.Finish(screen.Entry.EnterNote(position => new SetPitchCommand(position, pitch, StaffPitch.ChooseString)));
    }
}
