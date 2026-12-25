using AlphaTab.Model;

namespace GuitarProWizard.Core.Export;

/// <summary>What alphaTab's MIDI writer makes of a note, for the steps that look its events up again.</summary>
internal static class NoteEvents
{
    /// <summary>
    /// True when the note is struck: it has a note-on of its own. A tied piece has none (a tied tremolo note has strokes of its own), and neither has
    /// the note a legato slide leads to, unless the wheel cannot give it (<see cref="LegatoSlides.StartsOwnNote"/>).
    /// </summary>
    public static bool HasOwnStart(Note note)
    {
        bool isTiedPiece = note.IsTieDestination && !NoteStrokes.IsPlayedInStrokes(note);
        bool isSlidInto = LegatoSlides.IsTarget(note) && !LegatoSlides.StartsOwnNote(note);
        return !isTiedPiece && !isSlidInto;
    }
}
