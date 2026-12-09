using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>What the fretboard and the keyboard show of the song: the notes of the beat under the cursor (the first voice of the cursor's track).</summary>
public static class PaneNotes
{
    /// <summary>The spots of the cursor's notes on a stringed track (none on a track without strings or on an empty beat).</summary>
    public static IReadOnlyList<FretSpot> SpotsAtCursor(EditorScreen screen) =>
        NotesAtCursor(screen).Where(note => note.IsStringed).Select(note => new FretSpot((int)note.String, (int)note.Fret)).ToList();

    /// <summary>The sounding pitches of the cursor's notes, lowest first.</summary>
    public static IReadOnlyList<int> PitchesAtCursor(EditorScreen screen) =>
        NotesAtCursor(screen).Select(MusicReader.SoundingPitch).Order().ToList();

    private static IEnumerable<Note> NotesAtCursor(EditorScreen screen) => screen.Cursor.CurrentBeat?.Notes ?? [];
}
