using AlphaTab.Model;

namespace GuitarProWizard.Core.Export;

/// <summary>What alphaTab's MIDI writer makes of a note, for the steps that look its events up again.</summary>
internal static class NoteEvents
{
    /// <summary>
    /// True when the note is struck: it has a note-on of its own. A tied piece has none (a tied tremolo note has strokes of its own), and neither has
    /// the note a legato slide leads to.
    /// </summary>
    public static bool HasOwnStart(Note note)
    {
        bool isTiedPiece = note.IsTieDestination && !NoteStrokes.IsPlayedInStrokes(note);
        bool isLegatoSlideTarget = note.SlideOrigin?.SlideOutType == SlideOutType.Legato;
        return !isTiedPiece && !isLegatoSlideTarget;
    }
}
