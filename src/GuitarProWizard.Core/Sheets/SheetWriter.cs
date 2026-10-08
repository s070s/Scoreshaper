using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Sheets;

/// <summary>
/// Makes the printed sheet (PDF) of one part: an own copy of the part is tidied for reading, proven to hold exactly
/// the same notes, drawn and put on pages. The part's .gp and .mid files are never changed by any of this.
/// </summary>
public static class SheetWriter
{
    public const string Extension = ".pdf";

    private const double PointsPerMillimetre = 72.0 / 25.4;
    private const double NormalStaffMillimetres = 7.0;
    private const double LargeStaffMillimetres = 8.5;

    /// <param name="partGuitarProBytes">The part as written to its .gp file (the sheet is made from exactly that).</param>
    /// <param name="readPart">Those bytes already read by the output check, or null; it becomes the sheet's own copy.</param>
    public static SheetFile Make(byte[] partGuitarProBytes, SheetHeading heading, SheetSettings sheet, AlphaTab.Model.Score? readPart = null) =>
        TimeLimit.Run(() => MakeNow(partGuitarProBytes, heading, sheet, readPart), "The sheet writer did not finish for this part");

    /// <summary>Points per alphaTab drawing unit, from the chosen note size.</summary>
    public static double DrawingScale(SheetSettings sheet)
    {
        double staffMillimetres = sheet.NoteSize == SheetNoteSize.Large ? LargeStaffMillimetres : NormalStaffMillimetres;
        return staffMillimetres * PointsPerMillimetre / SheetRenderer.StaffHeight;
    }

    /// <summary>The tidied, checked and drawn part (used by Make and by previews).</summary>
    public static SheetDrawing Draw(byte[] partGuitarProBytes, SheetSettings sheet, AlphaTab.Model.Score? readPart = null)
    {
        // alphaTab reads one file at a time for the whole program, so a part read once is used for everything: the
        // notes are recorded before tidying instead of reading the part twice.
        var copy = readPart ?? ScoreReader.Load(partGuitarProBytes);
        var before = SheetVerifier.Record(copy);
        SheetCleaner.Clean(copy, sheet);
        string problem = SheetVerifier.Compare(before, copy, sheet.CloseGaps);
        if (problem.Length > 0)
        {
            throw new InvalidDataException($"the tidied sheet did not match the part ({problem}).");
        }

        double width = SheetPdfWriter.MusicWidth(sheet.Paper) / DrawingScale(sheet);
        var drawing = DrawWithFallback(partGuitarProBytes, copy, sheet, width);
        if (drawing.Pieces.Count == 0)
        {
            throw new InvalidDataException("alphaTab drew no music for this part.");
        }

        if (drawing.MissingSymbols.Count > 0)
        {
            string codes = string.Join(", ", drawing.MissingSymbols.Select(code => $"U+{code:X4}"));
            throw new InvalidDataException($"the music font has no symbol for {codes}.");
        }

        return drawing;
    }

    /// <summary>
    /// alphaTab's layout fails on a few rare parts when it joins empty bars or hides staves; such a part is drawn again
    /// without those two display extras (the notes are the same, already checked).
    /// </summary>
    private static SheetDrawing DrawWithFallback(byte[] partGuitarProBytes, AlphaTab.Model.Score copy, SheetSettings sheet, double width)
    {
        try
        {
            return SheetRenderer.Draw(copy, sheet, width);
        }
        catch (InvalidDataException) when (sheet.MultiBarRests || sheet.HideEmptyStaves)
        {
            var plainer = new SheetSettings
            {
                Paper = sheet.Paper, Staves = sheet.Staves, BarsPerLine = sheet.BarsPerLine, NoteSize = sheet.NoteSize,
                TidyRests = sheet.TidyRests, HideEmptyVoices = sheet.HideEmptyVoices, CloseGaps = sheet.CloseGaps,
                MultiBarRests = false, HideEmptyStaves = false,
            };
            var fresh = ScoreReader.Load(partGuitarProBytes);
            SheetCleaner.Clean(fresh, plainer);
            return SheetRenderer.Draw(fresh, plainer, width);
        }
    }

    private static SheetFile MakeNow(byte[] partGuitarProBytes, SheetHeading heading, SheetSettings sheet, AlphaTab.Model.Score? readPart)
    {
        var drawing = Draw(partGuitarProBytes, sheet, readPart);
        return SheetPdfWriter.Write(drawing, heading, sheet.Paper, DrawingScale(sheet));
    }
}
