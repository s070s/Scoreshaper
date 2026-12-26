using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A click on the fretboard, the keyboard or the drum pad: it puts a note at the cursor, or takes it away when the note is there already. A new note is entered
/// as typing enters it (<see cref="NoteEntry.EnterNote"/>), a removed one by <see cref="DeleteSelectionCommand"/>; each is one undo step. Like typing, a click
/// ends the selection.
/// </summary>
public static class PaneEntry
{
    /// <summary>The small hint next to a drum button of the Percussion pane: the General MIDI key that plays the drum, as its number and its note name ("36 C2"), so a MIDI keyboard player knows the key.</summary>
    public static string DrumKeyHint(int sound) => $"{sound} {NoteNames.ToName(sound)}";

    /// <summary>
    /// A click on a fretboard spot: the note on that string and fret is removed; any other click puts that fret on the string (a note on the
    /// string with another fret moves to the clicked fret).
    /// </summary>
    public static EditResult ToggleSpot(EditorScreen screen, FretSpot spot)
    {
        screen.Selection.Clear();
        var existing = screen.Cursor.EditBeat?.GetNoteOnString(spot.StringNumber);
        if (existing is not null && (int)existing.Fret == spot.Fret)
        {
            return Remove(screen, spot.StringNumber);
        }

        // The board also draws the columns of higher notes in the song; nothing new goes there.
        int highest = BarRules.HighestFret(screen.Cursor.CurrentStaff);
        if (spot.Fret > highest)
        {
            return EditResult.Refused(EditorSidePanel.FretWords(highest));
        }

        return screen.Finish(screen.Entry.EnterFret(spot.StringNumber, spot.Fret));
    }

    /// <summary>
    /// A click on a keyboard key: a note of that pitch at the cursor is removed; otherwise the pitch is entered on a free string that
    /// ScoreShaper chooses near the hand, as a typed letter does (on a track without strings it joins the beat's notes).
    /// </summary>
    public static EditResult TogglePitch(EditorScreen screen, int pitch)
    {
        screen.Selection.Clear();
        var existing = screen.Cursor.EditBeat?.Notes.FirstOrDefault(note => !note.IsPercussion && (int)note.RealValue == pitch);
        if (existing is not null)
        {
            return Remove(screen, Selection.NoteKey(existing));
        }

        return screen.Finish(screen.Entry.EnterNote(position => new SetPitchCommand(position, pitch, StaffPitch.ChooseString)));
    }

    /// <summary>
    /// A click on a drum of the drum pane: the hit of that drum at the cursor is taken off; otherwise the hit is put on the beat (a rest becomes a hit of the
    /// same length, the beat keeps its other hits). Refused when the cursor is not in a drum track.
    /// </summary>
    public static EditResult ToggleDrum(EditorScreen screen, int sound)
    {
        screen.Selection.Clear();
        if (!screen.Score.Tracks[screen.Cursor.Track].Staves[0].IsPercussion)
        {
            return EditResult.Refused(DrumHits.NotADrumTrack);
        }

        if (screen.Cursor.EditBeat is { } beat && DrumHits.Find(beat, sound) is { } hit)
        {
            return Remove(screen, Selection.NoteKey(hit));
        }

        return screen.Finish(screen.Entry.EnterNote(position => new AddDrumHitCommand(position, sound)));
    }

    // Deleted as a selected note is, so its grace note or flam goes with it.
    private static EditResult Remove(EditorScreen screen, int noteKey) =>
        screen.Apply(new DeleteSelectionCommand([new SelectedItem(screen.Cursor.Position!, noteKey)]));
}
