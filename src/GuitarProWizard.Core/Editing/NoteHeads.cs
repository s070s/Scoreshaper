using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>A special head (x, diamond, slash) is kept in the note's style, which alphaTab's copy of a note leaves out.</summary>
internal static class NoteHeads
{
    /// <summary>Gives the copy a style of its own with the head of the original; colours are set again for drawing.</summary>
    public static void Copy(Note from, Note to)
    {
        if (from.Style?.NoteHead is not { } head)
        {
            return;
        }

        to.Style = new NoteStyle { NoteHead = head, NoteHeadCenterOnStem = from.Style.NoteHeadCenterOnStem };
    }
}
