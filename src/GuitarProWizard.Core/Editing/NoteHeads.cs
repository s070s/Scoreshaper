using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A special head (x, diamond, slash) is kept in the note's style, which alphaTab's copy of a note leaves out. The head is the finished sign for one
/// length (a half note's is hollow), so a new length needs the sign of the same kind for that length.
/// </summary>
internal static class NoteHeads
{
    // The signs alphaTab's MusicXML reading chooses from, each kind as double whole, whole, half and shorter.
    private static readonly MusicFontSymbol[][] SignsOfKinds =
    [
        [MusicFontSymbol.NoteheadDoubleWhole, MusicFontSymbol.NoteheadWhole, MusicFontSymbol.NoteheadHalf, MusicFontSymbol.NoteheadBlack],
        [MusicFontSymbol.NoteheadXDoubleWhole, MusicFontSymbol.NoteheadXWhole, MusicFontSymbol.NoteheadXHalf, MusicFontSymbol.NoteheadXBlack],
        [MusicFontSymbol.NoteheadDiamondDoubleWhole, MusicFontSymbol.NoteheadDiamondWhole, MusicFontSymbol.NoteheadDiamondHalf, MusicFontSymbol.NoteheadDiamondBlack],
        [MusicFontSymbol.NoteheadCircleXDoubleWhole, MusicFontSymbol.NoteheadCircleXWhole, MusicFontSymbol.NoteheadCircleXHalf, MusicFontSymbol.NoteheadCircleX],
        [MusicFontSymbol.NoteheadCircledDoubleWhole, MusicFontSymbol.NoteheadCircledWhole, MusicFontSymbol.NoteheadCircledHalf, MusicFontSymbol.NoteheadCircledBlack],
        [MusicFontSymbol.NoteheadTriangleUpDoubleWhole, MusicFontSymbol.NoteheadTriangleUpWhole, MusicFontSymbol.NoteheadTriangleUpHalf, MusicFontSymbol.NoteheadTriangleUpBlack],
        [MusicFontSymbol.NoteheadTriangleDownDoubleWhole, MusicFontSymbol.NoteheadTriangleDownWhole, MusicFontSymbol.NoteheadTriangleDownHalf, MusicFontSymbol.NoteheadTriangleDownBlack],
        [MusicFontSymbol.NoteheadTriangleRightWhite, MusicFontSymbol.NoteheadTriangleRightWhite, MusicFontSymbol.NoteheadTriangleRightWhite, MusicFontSymbol.NoteheadTriangleRightBlack],
        [MusicFontSymbol.NoteheadClusterDoubleWhole3rd, MusicFontSymbol.NoteheadClusterWhole3rd, MusicFontSymbol.NoteheadClusterHalf3rd, MusicFontSymbol.NoteheadClusterQuarter3rd],
        [MusicFontSymbol.NoteheadSlashedDoubleWhole1, MusicFontSymbol.NoteheadSlashedWhole1, MusicFontSymbol.NoteheadSlashedHalf1, MusicFontSymbol.NoteheadSlashedBlack1],
        [MusicFontSymbol.NoteheadSlashedDoubleWhole2, MusicFontSymbol.NoteheadSlashedWhole2, MusicFontSymbol.NoteheadSlashedHalf2, MusicFontSymbol.NoteheadSlashedBlack2],
        [MusicFontSymbol.NoteheadPlusDoubleWhole, MusicFontSymbol.NoteheadPlusWhole, MusicFontSymbol.NoteheadPlusHalf, MusicFontSymbol.NoteheadPlusBlack],
        [MusicFontSymbol.NoteheadSquareWhite, MusicFontSymbol.NoteheadSquareWhite, MusicFontSymbol.NoteheadSquareWhite, MusicFontSymbol.NoteheadSquareBlack],
        [MusicFontSymbol.NoteheadSlashWhiteWhole, MusicFontSymbol.NoteheadSlashWhiteWhole, MusicFontSymbol.NoteheadSlashWhiteHalf, MusicFontSymbol.NoteheadSlashHorizontalEnds],
        [MusicFontSymbol.NoteShapeTriangleLeftWhite, MusicFontSymbol.NoteShapeTriangleLeftWhite, MusicFontSymbol.NoteShapeTriangleLeftWhite, MusicFontSymbol.NoteShapeTriangleLeftBlack],
        [MusicFontSymbol.NoteShapeTriangleRightWhite, MusicFontSymbol.NoteShapeTriangleRightWhite, MusicFontSymbol.NoteShapeTriangleRightWhite, MusicFontSymbol.NoteShapeTriangleRightBlack],
        [MusicFontSymbol.NoteShapeTriangleUpWhite, MusicFontSymbol.NoteShapeTriangleUpWhite, MusicFontSymbol.NoteShapeTriangleUpWhite, MusicFontSymbol.NoteShapeTriangleUpBlack],
        [MusicFontSymbol.NoteShapeTriangleRoundWhite, MusicFontSymbol.NoteShapeTriangleRoundWhite, MusicFontSymbol.NoteShapeTriangleRoundWhite, MusicFontSymbol.NoteShapeTriangleRoundBlack],
        [MusicFontSymbol.NoteShapeSquareWhite, MusicFontSymbol.NoteShapeSquareWhite, MusicFontSymbol.NoteShapeSquareWhite, MusicFontSymbol.NoteShapeSquareBlack],
        [MusicFontSymbol.NoteShapeDiamondWhite, MusicFontSymbol.NoteShapeDiamondWhite, MusicFontSymbol.NoteShapeDiamondWhite, MusicFontSymbol.NoteShapeDiamondBlack],
        [MusicFontSymbol.NoteShapeMoonWhite, MusicFontSymbol.NoteShapeMoonWhite, MusicFontSymbol.NoteShapeMoonWhite, MusicFontSymbol.NoteShapeMoonBlack],
        [MusicFontSymbol.NoteShapeRoundWhite, MusicFontSymbol.NoteShapeRoundWhite, MusicFontSymbol.NoteShapeRoundWhite, MusicFontSymbol.NoteShapeRoundBlack],
    ];

    /// <summary>Gives the beat a new length. With a new note value the heads of its notes take the sign of it; with the same one they stay as they are.</summary>
    public static void SetLength(Beat beat, Duration duration, int dots)
    {
        bool isNewValue = beat.Duration != duration;
        beat.Duration = duration;
        beat.Dots = dots;
        if (!isNewValue)
        {
            return;
        }

        foreach (var note in beat.Notes)
        {
            Renew(note, duration);
        }
    }

    /// <summary>Gives a note with a head of a known kind the sign of that kind for this note value.</summary>
    public static void Renew(Note note, Duration duration)
    {
        if (note.Style?.NoteHead is not { } head || SignsOfKinds.FirstOrDefault(signs => signs.Contains(head)) is not { } kind)
        {
            return;
        }

        note.Style.NoteHead = kind[Place(duration)];
    }

    /// <summary>
    /// A MusicXML file can name the normal head (with brackets for a ghost note, which the ghost mark keeps). Without a stored sign the head is drawn
    /// by the length. A drum keeps it: there no sign means the head of the drum, which can be another one.
    /// </summary>
    public static void TakeNormalOff(Score score)
    {
        var pitched = ScoreFacts.AllNotes(score).Where(note => !note.Beat.Voice.Bar.Staff.IsPercussion);
        foreach (var note in pitched)
        {
            if (note.Style?.NoteHead is { } head && SignsOfKinds[0].Contains(head))
            {
                note.Style.NoteHead = null;
            }
        }
    }

    /// <summary>Puts the head of a saved copy back on a note that an undo restores: the style object is not among the restored values.</summary>
    public static void Restore(Note saved, Note note)
    {
        if (saved.Style?.NoteHead is { } head && note.Style is not null)
        {
            note.Style.NoteHead = head;
        }
    }

    /// <summary>The place of a note value in the signs of a kind: double whole (or longer), whole, half, shorter.</summary>
    private static int Place(Duration duration) => duration switch
    {
        Duration.QuadrupleWhole or Duration.DoubleWhole => 0,
        Duration.Whole => 1,
        Duration.Half => 2,
        _ => 3,
    };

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
