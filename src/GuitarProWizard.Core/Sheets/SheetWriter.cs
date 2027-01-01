using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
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

    /// <summary>
    /// Music sizes tried, largest first, when lines are too full (a share of the chosen note size). 0.65 of Normal is a 4.6 mm staff, about a pocket score;
    /// smaller, notes and tab numbers get hard to read on a music stand.
    /// </summary>
    private static readonly double[] SmallerSizesForNormal = [0.85, 0.75, 0.65];
    /// <summary>Large never gets a smaller staff than Normal: 0.85 of it is 7.2 mm.</summary>
    private static readonly double[] SmallerSizesForLarge = [0.85];
    private const int FewestBarsPerLine = 2;
    private const double ChosenMusicSize = 1;
    /// <summary>With alphaTab's stretch force at 0 a bar takes only the least width at which its numbers do not touch.</summary>
    private const double LeastStretchForce = 0;

    /// <summary>The part's file bytes and, when known, each track's instrument family as decided on the whole song.</summary>
    private sealed record PartSource(byte[] GuitarProBytes, IReadOnlyList<Music.InstrumentFamily>? Families, IReadOnlyList<int>? SongBars,
        AlphaTab.Model.BarNumberDisplay? BarNumbers = null, IReadOnlyList<string>? ShortNames = null);

    /// <param name="partGuitarProBytes">The part as written to its .gp file (the sheet is made from exactly that).</param>
    /// <param name="readPart">Those bytes already read by the output check, or null; it becomes the sheet's own copy.</param>
    /// <param name="families">Each track's family as decided on the whole song (a singer is partly found by lyrics,
    /// which the part may no longer carry), or null to decide on the part.</param>
    /// <param name="songBars">The song's own bar number (1-based) of each bar of the part, shown at the start of each line, or
    /// null to number the lines by the part's own bars.</param>
    /// <param name="barNumbers">The bar numbers chosen for the open song, or null to read them from the bytes.</param>
    public static SheetFile Make(byte[] partGuitarProBytes, SheetHeading heading, SheetSettings sheet, AlphaTab.Model.Score? readPart = null,
        IReadOnlyList<Music.InstrumentFamily>? families = null, IReadOnlyList<int>? songBars = null, AlphaTab.Model.BarNumberDisplay? barNumbers = null,
        IReadOnlyList<string>? shortNames = null) =>
        TimeLimit.Run(() => MakeNow(new PartSource(partGuitarProBytes, families, songBars, barNumbers, shortNames), heading, sheet, readPart),
            "The sheet writer did not finish for this part");

    /// <summary>What the Notation page adds to its Result line while the Editor's Concert pitch is on, which the sheets of a run follow too; "" without sheets.</summary>
    public static string ConcertPitchSentence(SheetSettings sheet, bool concertPitch, bool formatWritesSongs) =>
        concertPitch && sheet.MakeSheets && formatWritesSongs ? " Sheets are written at concert pitch (Editor, View menu)." : "";

    /// <summary>Points per alphaTab drawing unit at the chosen note size (each piece's Size scales it further).</summary>
    public static double DrawingScale(SheetSettings sheet)
    {
        double staffMillimetres = sheet.NoteSize == SheetNoteSize.Large ? LargeStaffMillimetres : NormalStaffMillimetres;
        return staffMillimetres * PointsPerMillimetre / SheetRenderer.StaffHeight;
    }

    private static double[] SmallerSizesFor(SheetNoteSize noteSize) => noteSize == SheetNoteSize.Large ? SmallerSizesForLarge : SmallerSizesForNormal;

    /// <summary>The tidied, checked and drawn part (used by Make and by previews).</summary>
    public static SheetDrawing Draw(byte[] partGuitarProBytes, SheetSettings sheet, AlphaTab.Model.Score? readPart = null,
        IReadOnlyList<Music.InstrumentFamily>? families = null, IReadOnlyList<int>? songBars = null, double? firstPageRoom = null) =>
        Draw(new PartSource(partGuitarProBytes, families, songBars), sheet, readPart, firstPageRoom);

    private static SheetDrawing Draw(PartSource source, SheetSettings sheet, AlphaTab.Model.Score? readPart, double? firstPageRoom)
    {
        // alphaTab reads one file at a time for the whole program, so a part read once is used for everything: the
        // notes are recorded before tidying instead of reading the part twice.
        var copy = readPart ?? ScoreReader.Load(source.GuitarProBytes);
        var before = SheetVerifier.Record(copy);
        SheetCleaner.Clean(copy, sheet);
        string problem = SheetVerifier.Compare(before, copy, sheet.CloseGaps);
        if (problem.Length > 0)
        {
            throw new InvalidDataException($"the tidied sheet did not match the part ({problem}).");
        }

        double width = SheetPdfWriter.MusicWidth(sheet.Paper) / DrawingScale(sheet);
        var drawing = DrawWithFallback(source, copy, sheet, width);
        if (SheetRules.FitTwoBarsApplies(sheet))
        {
            drawing = FitTwoBarsPerLine(source, copy, sheet, width, drawing);
        }
        else if (sheet.BarsPerLine > 0)
        {
            drawing = FitFixedBarsPerLine(source, copy, sheet, width, drawing);
        }

        if (firstPageRoom is { } room)
        {
            drawing = FitTallestLine(source, copy, sheet, width, drawing, room);
        }

        if (drawing.Pieces.Count == 0)
        {
            throw new InvalidDataException($"No music could be drawn for this part. {ErrorText.TryAgainOrSupport}");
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
    private static SheetDrawing DrawWithFallback(PartSource source, AlphaTab.Model.Score copy, SheetSettings sheet, double width,
        IReadOnlyList<int>? lineBreaks = null, double? stretchForce = null)
    {
        try
        {
            return DrawBroken(source, copy, sheet, width, lineBreaks, stretchForce);
        }
        catch (InvalidDataException) when (sheet.MultiBarRests || sheet.HideEmptyStaves)
        {
            var plainer = sheet.WithoutSpaceSavers();
            var fresh = ScoreReader.Load(source.GuitarProBytes);
            SheetCleaner.Clean(fresh, plainer);
            return DrawBroken(source, fresh, plainer, width, lineBreaks, stretchForce);
        }
    }

    /// <summary>Draws with a new line before each of these bars; the breaks are taken off again, because the same copy is drawn several times.</summary>
    private static SheetDrawing DrawBroken(PartSource source, AlphaTab.Model.Score score, SheetSettings sheet, double width,
        IReadOnlyList<int>? lineBreaks, double? stretchForce)
    {
        var breaksBefore = score.Tracks.Select(track => track.LineBreaks).ToList();
        try
        {
            if (lineBreaks is { Count: > 0 })
            {
                foreach (var track in score.Tracks)
                {
                    track.LineBreaks = new AlphaTab.Core.EcmaScript.Set<double>(lineBreaks.Select(bar => (double)bar));
                }
            }

            return SheetRenderer.Draw(score, sheet, width, source.Families, source.SongBars, source.BarNumbers, stretchForce, source.ShortNames);
        }
        finally
        {
            for (int index = 0; index < breaksBefore.Count; index++)
            {
                score.Tracks[index].LineBreaks = breaksBefore[index];
            }
        }
    }

    /// <summary>
    /// A line much taller than the page (a large band) would be shrunk as a finished picture, which makes it narrower too. The whole part is then
    /// drawn with smaller music instead, so all pages have one note size and the music fills the width.
    /// </summary>
    private static SheetDrawing FitTallestLine(PartSource source, AlphaTab.Model.Score copy, SheetSettings sheet, double width, SheetDrawing drawing, double room)
    {
        if (TallestLineFits(drawing, sheet, room, PagePlanner.SmallestExtraShrink))
        {
            return drawing;
        }

        SheetDrawing? chosen = null;
        foreach (double size in SmallerSizesFor(sheet.NoteSize).Where(size => size < drawing.MusicSize))
        {
            chosen = TryDrawSmaller(source, copy, sheet, width, size) ?? chosen;
            if (chosen != null && TallestLineFits(chosen, sheet, room, 1))
            {
                break;
            }
        }

        return chosen == null ? drawing : WithNormalHeader(drawing, chosen);
    }

    /// <summary>True when every line of music keeps at least this share of its size on a page with this much room.</summary>
    private static bool TallestLineFits(SheetDrawing drawing, SheetSettings sheet, double room, double share)
    {
        double scale = DrawingScale(sheet);
        return drawing.Pieces.Where(piece => !IsAboveTheMusic(piece)).All(piece => room >= SheetPdfWriter.LineHeight(piece, scale) * share);
    }

    /// <summary>
    /// Draws the music smaller, step by step, until every line holds at least two bars. The size with the fewest
    /// one-bar lines is kept (the larger size when equal), so the music never gets smaller for nothing. The tuning
    /// and chord boxes above the first line keep the normal size.
    /// </summary>
    private static SheetDrawing FitTwoBarsPerLine(PartSource source, AlphaTab.Model.Score copy, SheetSettings sheet, double width, SheetDrawing normal)
    {
        var best = FindFewestOneBarLines(source, copy, sheet, width, normal);
        return best == normal ? normal : WithNormalHeader(normal, best);
    }

    /// <summary>The drawing with the fewest one-bar lines: the normal one or one drawn smaller.</summary>
    private static SheetDrawing FindFewestOneBarLines(PartSource source, AlphaTab.Model.Score copy, SheetSettings sheet, double width, SheetDrawing normal)
    {
        var best = normal;
        int bestOneBarLines = OneBarLines(normal);
        foreach (double size in SmallerSizesFor(sheet.NoteSize))
        {
            if (bestOneBarLines == 0)
            {
                return best;
            }

            var smaller = TryDrawSmaller(source, copy, sheet, width, size);
            if (smaller == null)
            {
                return best;
            }

            int oneBarLines = OneBarLines(smaller);
            if (oneBarLines < bestOneBarLines)
            {
                best = smaller;
                bestOneBarLines = oneBarLines;
            }
        }

        return best;
    }

    /// <summary>
    /// With a chosen number of bars per line alphaTab never makes the notes smaller, so busy bars run into each other. The
    /// music is drawn at the largest size at which every line has room for its bars. When even the smallest size is too
    /// large, only the lines that are still too full get fewer bars.
    /// </summary>
    private static SheetDrawing FitFixedBarsPerLine(PartSource source, AlphaTab.Model.Score copy, SheetSettings sheet, double width, SheetDrawing normal)
    {
        var groupStarts = GroupStarts(copy, sheet);
        var measuredStarts = new List<int>();
        double size = ChosenMusicSize;
        foreach (double tried in SmallerSizesFor(sheet.NoteSize).Prepend(ChosenMusicSize))
        {
            var starts = MeasureLineStarts(source, copy, sheet, width / tried, groupStarts);
            if (starts == null)
            {
                return normal;
            }

            size = tried;
            measuredStarts = starts;
            bool everyGroupFits = starts.All(start => start == 0 || groupStarts.Contains(start));
            if (everyGroupFits)
            {
                break;
            }
        }

        bool hasFullLines = measuredStarts.Any(start => start != 0 && !groupStarts.Contains(start));
        if (size == ChosenMusicSize && !hasFullLines)
        {
            return normal;
        }

        var smaller = TryDrawSmaller(source, copy, sheet, width, size, hasFullLines ? measuredStarts : null);
        return smaller == null ? normal : WithNormalHeader(normal, smaller);
    }

    /// <summary>The first bar of each group of the chosen number of drawn bars, after the first group; a joined rest counts as one bar.</summary>
    private static List<int> GroupStarts(AlphaTab.Model.Score score, SheetSettings sheet)
    {
        bool joinsRests = sheet.MultiBarRests && Editing.SimileRests.CanCountAsMusic;
        var runs = joinsRests
            ? Editing.MultiBarRestRuns.Runs(score, score.Tracks.ToList(), 0, score.MasterBars.Count - 1)
            : [];
        var drawnBars = Enumerable.Range(0, score.MasterBars.Count)
            .Where(bar => !runs.Any(run => bar > run.First && bar <= run.Last))
            .ToList();
        return drawnBars.Where((_, place) => place > 0 && place % sheet.BarsPerLine == 0).ToList();
    }

    /// <summary>The first bar of each line when the bars take their least width and each group starts a line; null when alphaTab cannot lay it out.</summary>
    private static List<int>? MeasureLineStarts(PartSource source, AlphaTab.Model.Score copy, SheetSettings sheet, double width, List<int> groupStarts)
    {
        try
        {
            var measured = DrawWithFallback(source, copy, sheet.WithBarsPerLine(0), width, groupStarts, LeastStretchForce);
            var starts = measured.Pieces.Where(piece => !IsAboveTheMusic(piece)).Select(piece => piece.FirstBar).Distinct().ToList();
            foreach (var piece in measured.Pieces)
            {
                piece.Picture.Dispose();
            }

            return starts;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>
    /// The part drawn at a smaller music size, or null when alphaTab cannot lay it out at that width (the sheet then
    /// keeps the size it has).
    /// </summary>
    private static SheetDrawing? TryDrawSmaller(PartSource source, AlphaTab.Model.Score copy, SheetSettings sheet, double width, double size,
        IReadOnlyList<int>? lineBreaks = null)
    {
        try
        {
            // A wider layout drawn at a smaller scale fills the same paper width with more music. The renderer puts back
            // what it changes, so drawing the tidied copy again gives the same result as a fresh read and no file is read.
            var drawing = DrawWithFallback(source, copy, sheet, width / size, lineBreaks);
            var smallerPieces = drawing.Pieces.Select(piece => piece with { Size = size }).ToList();
            return drawing with { Pieces = smallerPieces };
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>
    /// The smaller lines of music below the normal drawing's tuning and chord boxes. The smaller drawing's own boxes
    /// were laid out for its wider layout, so they would not fit the page at the normal size.
    /// </summary>
    private static SheetDrawing WithNormalHeader(SheetDrawing normal, SheetDrawing smaller)
    {
        var header = normal.Pieces.TakeWhile(IsAboveTheMusic);
        var music = smaller.Pieces.SkipWhile(IsAboveTheMusic);
        var pieces = header.Concat(music).ToList();
        var missingSymbols = normal.MissingSymbols.Union(smaller.MissingSymbols).ToList();
        var unprintedLetters = normal.UnprintedLetters.Union(smaller.UnprintedLetters).ToList();
        return new SheetDrawing(pieces, missingSymbols) { UnprintedLetters = unprintedLetters };
    }

    /// <summary>True for the tuning and chord boxes drawn above the first line of music (they belong to no bar).</summary>
    private static bool IsAboveTheMusic(SheetPiece piece) => piece.FirstBar == SheetRenderer.NoBar;

    /// <summary>Lines of music that hold a single bar; the last line is not counted (a part may end with one bar).</summary>
    private static int OneBarLines(SheetDrawing drawing)
    {
        // A line's first bar is enough: the next line starts where this one ends (a multi-bar rest counts all its bars).
        var lineStarts = drawing.Pieces.Where(piece => !IsAboveTheMusic(piece)).Select(piece => piece.FirstBar).Distinct().ToList();
        int oneBarLines = 0;
        for (int line = 0; line + 1 < lineStarts.Count; line++)
        {
            int barsInLine = lineStarts[line + 1] - lineStarts[line];
            if (barsInLine < FewestBarsPerLine)
            {
                oneBarLines++;
            }
        }

        return oneBarLines;
    }

    private static SheetFile MakeNow(PartSource source, SheetHeading heading, SheetSettings sheet, AlphaTab.Model.Score? readPart)
    {
        var drawing = Draw(source, sheet, readPart, SheetPdfWriter.FirstPageMusicRoom(heading, sheet.Paper));
        return SheetPdfWriter.Write(drawing, heading, sheet.Paper, DrawingScale(sheet)) with { Drawing = drawing };
    }
}
