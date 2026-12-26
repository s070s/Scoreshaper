using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>What the fretboard and the keyboard show of the song: the notes of the beat under the cursor (the first voice of the cursor's track).</summary>
public static class PaneNotes
{
    /// <summary>
    /// The spots of the cursor's notes on a stringed track (none on a track without strings or on an empty beat). A note below its open string has
    /// no place on a neck and is left out (<see cref="LowerThanOpenLine"/>).
    /// </summary>
    public static IReadOnlyList<FretSpot> SpotsAtCursor(EditorScreen screen) =>
        NotesAtCursor(screen).Where(note => note.IsStringed && note.Fret >= 0).Select(note => new FretSpot((int)note.String, (int)note.Fret)).ToList();

    /// <summary>The line under the board that says how many notes it left out; "" when it shows them all.</summary>
    public static string LowerThanOpenLine(EditorScreen screen)
    {
        int count = NotesAtCursor(screen).Count(note => note.IsStringed && note.Fret < 0);
        return count switch
        {
            0 => "",
            1 => "1 note is lower than its open string and cannot be shown here.",
            _ => $"{count} notes are lower than their open strings and cannot be shown here.",
        };
    }

    /// <summary>The sounding pitches of the cursor's notes, lowest first.</summary>
    public static IReadOnlyList<int> PitchesAtCursor(EditorScreen screen) =>
        NotesAtCursor(screen).Select(MusicReader.SoundingPitch).Order().ToList();

    private static IEnumerable<Note> NotesAtCursor(EditorScreen screen) => screen.Cursor.CurrentBeat?.Notes ?? [];
}
