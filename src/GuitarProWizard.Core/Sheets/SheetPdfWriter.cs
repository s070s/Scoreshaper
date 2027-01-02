using GuitarProWizard.Core.Settings;
using SkiaSharp;

namespace GuitarProWizard.Core.Sheets;

/// <summary>The heading of a sheet: the song title, the part line and a details line (each may be empty).</summary>
public sealed record SheetHeading(string Title, string PartLine, string DetailsLine)
{
    /// <summary>A short remark on the first page under the other lines (for example the parts missing from a song PDF); "" for none.</summary>
    public string Note { get; init; } = "";
}

/// <summary>One part of a PDF: its drawn music and its heading.</summary>
public sealed record SheetSection(SheetDrawing Drawing, SheetHeading Heading);

/// <summary>The title's lines and the font size (in points) they are drawn at.</summary>
public sealed record TitleLayout(IReadOnlyList<string> Lines, float Size);

/// <summary>A finished sheet: the PDF bytes and its number of pages (and, for one part's sheet, the drawing it was made from).</summary>
public sealed record SheetFile(byte[] Bytes, int PageCount)
{
    public SheetDrawing? Drawing { get; init; }

    /// <summary>The sentence about letters that could not be printed as written, or "".</summary>
    public string LetterNotice { get; init; } = "";
}

/// <summary>A text of the band above a line of music: its left end and width in points.</summary>
internal sealed record BandMark(string Text, bool IsBoxed, float Left, float Width);

/// <summary>Puts the drawn lines of music on PDF pages with a heading on page 1 and page numbers on every page.</summary>
public static class SheetPdfWriter
{
    private const float PointsPerMillimetre = 72f / 25.4f;
    private const float SideMargin = 15 * PointsPerMillimetre;
    private const float TopMargin = 12 * PointsPerMillimetre;
    private const float BottomMargin = 12 * PointsPerMillimetre;
    private const float MostExtraGap = 12 * PointsPerMillimetre;
    private const float GapBelowHeading = 5 * PointsPerMillimetre;
    private const float FooterHeight = 6 * PointsPerMillimetre;
    private const float LabelBandHeight = 14;
    /// <summary>The band above a line that has a bar number but no section name.</summary>
    private const float NumberBandHeight = 10;
    private const float LabelBoxHeight = 11;
    private const float LabelPadding = 2.5f;
    private const float LabelGap = 4;

    private const float TitleSize = 16;
    private const float SmallestTitleSize = 11;
    private const float TitleSizeStep = 1;
    private const int MostTitleLines = 2;
    private const int MostNoteLines = 3;
    private const string Ellipsis = "…";
    private const float LineSize = 9.5f;
    private const float SmallSize = 8;
    private const float LabelSize = 8.5f;
    private const float LineSpacing = 1.35f;
    private const string TextFamily = "Segoe UI";

    /// <summary>A4 and Letter in points (1/72 inch).</summary>
    public static SKSize PageSize(PaperSize paper) => paper == PaperSize.Letter ? new SKSize(612, 792) : new SKSize(595.28f, 841.89f);

    /// <summary>The width of the music area in points; the music is laid out to exactly this width.</summary>
    public static float MusicWidth(PaperSize paper) => PageSize(paper).Width - 2 * SideMargin;

    /// <summary>
    /// The title on the first page: on one line at 16 pt when it fits, otherwise on up to two lines, shrinking down to
    /// 11 pt; a title that is still too long at 11 pt is cut with "…" at the end of the second line.
    /// </summary>
    public static TitleLayout LayOutTitle(string title, PaperSize paper) => LayOutTitle(title, MusicWidth(paper));

    private static TitleLayout LayOutTitle(string title, float maxWidth)
    {
        var typeface = SheetFonts.FindTypeface([TextFamily], bold: true, italic: false);
        for (float size = TitleSize; size >= SmallestTitleSize; size -= TitleSizeStep)
        {
            using var font = new SKFont(typeface, size);
            var lines = WrapWords(title, maxWidth, font);
            if (lines.Count <= MostTitleLines)
            {
                return new TitleLayout(lines, size);
            }
        }

        using var smallest = new SKFont(typeface, SmallestTitleSize);
        var cutLines = WrapWords(title, maxWidth, smallest).Take(MostTitleLines).ToList();
        cutLines[^1] = CutToWidth(cutLines[^1] + Ellipsis, maxWidth, smallest);
        return new TitleLayout(cutLines, SmallestTitleSize);
    }

    /// <summary>Breaks the text at spaces into lines no wider than the width; a single word wider than a line is broken inside.</summary>
    private static List<string> WrapWords(string text, float maxWidth, SKFont font)
    {
        var lines = new List<string>();
        string current = "";
        foreach (string word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = current.Length == 0 ? word : current + " " + word;
            if (SheetFonts.MeasureText(candidate, font) <= maxWidth)
            {
                current = candidate;
                continue;
            }

            if (current.Length > 0)
            {
                lines.Add(current);
            }

            current = word;
            while (SheetFonts.MeasureText(current, font) > maxWidth)
            {
                int fitting = CountFittingLetters(current, maxWidth, font);
                lines.Add(current[..fitting]);
                current = current[fitting..];
            }
        }

        if (current.Length > 0 || lines.Count == 0)
        {
            lines.Add(current);
        }

        return lines;
    }

    private static int CountFittingLetters(string text, float maxWidth, SKFont font)
    {
        int count = 1;
        while (count < text.Length && SheetFonts.MeasureText(text[..(count + 1)], font) <= maxWidth)
        {
            count++;
        }

        // Never split a letter that is written as two characters (emoji and rare symbols).
        bool splitsPair = count < text.Length && Music.TextCut.SplitsPair(text, count);
        if (splitsPair)
        {
            count = count > 1 ? count - 1 : count + 1;
        }

        return count;
    }

    /// <summary>The text with letters taken off before its last "…" until it fits the width.</summary>
    private static string CutToWidth(string textWithEllipsis, float maxWidth, SKFont font)
    {
        string text = textWithEllipsis[..^Ellipsis.Length];
        while (text.Length > 0 && SheetFonts.MeasureText(text + Ellipsis, font) > maxWidth)
        {
            text = text[..^1];
        }

        if (Music.TextCut.SplitsPair(text, text.Length))
        {
            text = text[..^1];
        }

        return text.TrimEnd() + Ellipsis;
    }

    /// <summary>A remark on the first page: wrapped to the music width on at most 3 lines, the last one cut with "…" when it is longer.</summary>
    public static IReadOnlyList<string> NoteLines(string note, PaperSize paper) => NoteLines(note, MusicWidth(paper));

    private static List<string> NoteLines(string note, float maxWidth)
    {
        if (note.Length == 0)
        {
            return [];
        }

        using var font = new SKFont(SheetFonts.FindTypeface([TextFamily], bold: false, italic: false), LineSize);
        var lines = WrapWords(note, maxWidth, font);
        if (lines.Count <= MostNoteLines)
        {
            return lines;
        }

        var kept = lines.Take(MostNoteLines).ToList();
        kept[^1] = CutToWidth(kept[^1] + Ellipsis, maxWidth, font);
        return kept;
    }

    /// <param name="drawingScale">Points per alphaTab drawing unit at the chosen note size (each piece's Size scales it further).</param>
    /// <param name="isDemo">True puts the Demo's line under every page number; null = the edition of this program.</param>
    public static SheetFile Write(SheetDrawing drawing, SheetHeading heading, PaperSize paper, double drawingScale, bool? isDemo = null)
    {
        string title = string.Join(" – ", new[] { heading.Title, heading.PartLine }.Where(text => text.Length > 0));
        return WriteSections([new SheetSection(drawing, heading)], paper, drawingScale, title, withBookmarks: false, isDemo);
    }

    /// <summary>
    /// One PDF with every part: each part starts on a new page with its own heading, page numbers run through the whole
    /// file, and each part has a bookmark named like its part line.
    /// </summary>
    public static SheetFile WriteBook(IReadOnlyList<SheetSection> sections, PaperSize paper, double drawingScale, string title, bool? isDemo = null) =>
        WriteSections(sections, paper, drawingScale, title, withBookmarks: true, isDemo);

    private static SheetFile WriteSections(IReadOnlyList<SheetSection> sections, PaperSize paper, double drawingScale, string title, bool withBookmarks, bool? isDemo)
    {
        var size = PageSize(paper);
        var plans = sections.Select(section => PlanPages(section.Drawing, section.Heading, size, drawingScale)).ToList();
        int totalPages = plans.Sum(pages => pages.Count);

        using var stream = new MemoryStream();
        // No dates in the file: the same part always gives the same bytes.
        var metadata = new SKDocumentPdfMetadata
        {
            Title = title,
            Creator = Settings.ProductInfo.Name,
            Producer = Settings.ProductInfo.Name,
            Creation = null,
            Modified = null,
        };
        var bookmarks = new List<PdfBookmark>();
        var unprinted = sections.SelectMany(section => section.Drawing.UnprintedLetters).ToHashSet();
        using (var document = SKDocument.CreatePdf(stream, metadata))
        {
            int pagesBefore = 0;
            for (int sectionIndex = 0; sectionIndex < sections.Count; sectionIndex++)
            {
                var section = sections[sectionIndex];
                string bookmarkName = section.Heading.PartLine.Length > 0 ? section.Heading.PartLine : $"Part {sectionIndex + 1}";
                bookmarks.Add(new PdfBookmark(bookmarkName, pagesBefore));
                for (int pageIndex = 0; pageIndex < plans[sectionIndex].Count; pageIndex++)
                {
                    var canvas = document.BeginPage(size.Width, size.Height);
                    DrawPage(canvas, section.Drawing, section.Heading, size, plans[sectionIndex], pageIndex, drawingScale, $"Page {pagesBefore + pageIndex + 1} of {totalPages}", DemoLineOf(isDemo), unprinted);
                    document.EndPage();
                }

                pagesBefore += plans[sectionIndex].Count;
            }

            document.Close();
        }

        byte[] bytes = stream.ToArray();
        return new SheetFile(withBookmarks ? PdfBookmarks.Add(bytes, bookmarks) : bytes, totalPages) { LetterNotice = SheetFonts.LetterNotice(unprinted) };
    }

    /// <summary>One page as a PNG picture (for checking the look; the PDF is drawn by the same code).</summary>
    public static byte[] PreviewPage(SheetDrawing drawing, SheetHeading heading, PaperSize paper, double drawingScale, int pageIndex, float dotsPerInch, bool? isDemo = null)
    {
        var size = PageSize(paper);
        var pages = PlanPages(drawing, heading, size, drawingScale);
        float zoom = dotsPerInch / 72f;
        using var surface = SKSurface.Create(new SKImageInfo((int)(size.Width * zoom), (int)(size.Height * zoom)));
        surface.Canvas.Clear(SKColors.White);
        surface.Canvas.Scale(zoom);
        int shownPage = Math.Min(pageIndex, pages.Count - 1);
        DrawPage(surface.Canvas, drawing, heading, size, pages, shownPage, drawingScale, $"Page {shownPage + 1} of {pages.Count}", DemoLineOf(isDemo), new HashSet<int>());
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static List<List<PiecePlacement>> PlanPages(SheetDrawing drawing, SheetHeading heading, SKSize size, double drawingScale)
    {
        float firstHeadingHeight = FirstPageHeadingHeight(heading, size.Width - 2 * SideMargin);
        float otherHeadingHeight = SmallSize * LineSpacing + GapBelowHeading;
        float pageSpace = size.Height - TopMargin - BottomMargin - FooterHeight;
        var heights = drawing.Pieces.Select(piece => LineHeight(piece, drawingScale)).ToList();
        return PagePlanner.Plan(heights, pageSpace - firstHeadingHeight, pageSpace - otherHeadingHeight, MostExtraGap);
    }

    /// <summary>The height of a piece on the page, with the band for its names and numbers.</summary>
    internal static double LineHeight(SheetPiece piece, double drawingScale) => piece.Height * PieceScale(piece, drawingScale) + BandHeight(piece);

    /// <summary>The height for music on page 1, below the heading.</summary>
    public static double FirstPageMusicRoom(SheetHeading heading, PaperSize paper)
    {
        var size = PageSize(paper);
        return size.Height - TopMargin - BottomMargin - FooterHeight - FirstPageHeadingHeight(heading, size.Width - 2 * SideMargin);
    }

    private static void DrawPage(SKCanvas canvas, SheetDrawing drawing, SheetHeading heading, SKSize size, List<List<PiecePlacement>> pages, int pageIndex, double drawingScale, string footer,
        string demoLine, ISet<int> unprinted)
    {
        using var letters = new SheetText(unprinted);
        float headingHeight = pageIndex == 0 ? DrawFirstHeading(canvas, letters, heading, size) : DrawOtherHeading(canvas, letters, heading, size);
        DrawPieces(canvas, letters, drawing.Pieces, pages[pageIndex], TopMargin + headingHeight, drawingScale, size.Width);
        DrawFooter(canvas, letters, footer, demoLine, size);
    }

    private static float FirstPageHeadingHeight(SheetHeading heading, float musicWidth)
    {
        int smallLines = SmallLinesOf(heading, musicWidth).Count;
        var title = LayOutTitle(heading.Title, musicWidth);
        return title.Size * LineSpacing * title.Lines.Count + smallLines * LineSize * LineSpacing + GapBelowHeading;
    }

    /// <summary>The lines below the title on the first page: the part line, the details line and the note, each wrapped to the music width.</summary>
    private static List<string> SmallLinesOf(SheetHeading heading, float musicWidth) =>
        [.. NoteLines(heading.PartLine, musicWidth), .. NoteLines(heading.DetailsLine, musicWidth), .. NoteLines(heading.Note, musicWidth)];

    internal static List<string> SmallLines(SheetHeading heading, PaperSize paper) => SmallLinesOf(heading, MusicWidth(paper));

    /// <summary>Title in bold, centred; the part, details and note lines below it. Returns the height used.</summary>
    private static float DrawFirstHeading(SKCanvas canvas, SheetText letters, SheetHeading heading, SKSize size)
    {
        float centre = size.Width / 2f;
        float baseline = TopMargin;
        var title = LayOutTitle(heading.Title, size.Width - 2 * SideMargin);
        using (var titleFont = new SKFont(SheetFonts.FindTypeface([TextFamily], bold: true, italic: false), title.Size))
        using (var paint = new SKPaint { IsAntialias = true, Color = SKColors.Black })
        {
            for (int lineIndex = 0; lineIndex < title.Lines.Count; lineIndex++)
            {
                // The first line sits one font size below the margin; the next lines follow at the line spacing.
                baseline += lineIndex == 0 ? title.Size : title.Size * LineSpacing;
                letters.Draw(canvas, title.Lines[lineIndex], centre, baseline, SKTextAlign.Center, titleFont, paint);
            }

            using var lineFont = new SKFont(SheetFonts.FindTypeface([TextFamily], bold: false, italic: false), LineSize);
            foreach (string line in SmallLinesOf(heading, size.Width - 2 * SideMargin))
            {
                baseline += LineSize * LineSpacing;
                letters.Draw(canvas, line, centre, baseline, SKTextAlign.Center, lineFont, paint);
            }
        }

        return FirstPageHeadingHeight(heading, size.Width - 2 * SideMargin);
    }

    /// <summary>Later pages: one small line with the title and part, and a thin rule below it.</summary>
    private static float DrawOtherHeading(SKCanvas canvas, SheetText letters, SheetHeading heading, SKSize size)
    {
        string text = string.Join(" · ", new[] { heading.Title, heading.PartLine }.Where(part => part.Length > 0));
        using var font = new SKFont(SheetFonts.FindTypeface([TextFamily], bold: false, italic: false), SmallSize);
        using var paint = new SKPaint { IsAntialias = true, Color = SKColors.Black };
        float baseline = TopMargin + SmallSize;
        float maxWidth = size.Width - 2 * SideMargin;
        if (SheetFonts.MeasureText(text, font) > maxWidth)
        {
            text = CutToWidth(text + Ellipsis, maxWidth, font);
        }

        letters.Draw(canvas, text, SideMargin, baseline, SKTextAlign.Left, font, paint);
        using var rule = new SKPaint { IsAntialias = true, Color = SKColors.Black, StrokeWidth = 0.5f, Style = SKPaintStyle.Stroke };
        float ruleY = baseline + 3;
        canvas.DrawLine(SideMargin, ruleY, size.Width - SideMargin, ruleY, rule);
        return SmallSize * LineSpacing + GapBelowHeading;
    }

    private static void DrawPieces(SKCanvas canvas, SheetText letters, IReadOnlyList<SheetPiece> pieces, List<PiecePlacement> placements, float musicTop, double drawingScale, float pageWidth)
    {
        foreach (var placement in placements)
        {
            var piece = pieces[placement.Piece];
            float top = musicTop + (float)placement.Top;
            float scale = (float)(PieceScale(piece, drawingScale) * placement.Scale);
            DrawBandText(canvas, letters, piece, top, scale, pageWidth);
            canvas.Save();
            canvas.Translate(SideMargin, top + BandHeight(piece));
            canvas.Scale(scale);
            canvas.DrawPicture(piece.Picture);
            canvas.Restore();
        }
    }

    /// <summary>Points per alphaTab drawing unit for this piece (the tuning may be larger than smaller-drawn music).</summary>
    private static double PieceScale(SheetPiece piece, double drawingScale) => drawingScale * piece.Size;

    /// <summary>Lines that start a section get a band above them for the section names; a numbered line gets one for its number.</summary>
    private static float BandHeight(SheetPiece piece) =>
        piece.Labels.Count > 0 ? LabelBandHeight : piece.SongBar > 0 ? NumberBandHeight : 0;

    /// <summary>
    /// The bar numbers, and the section names in bold in a thin box above their bars, like rehearsal marks in printed scores; a
    /// text never covers the one before it.
    /// </summary>
    private static void DrawBandText(SKCanvas canvas, SheetText letters, SheetPiece piece, float bandTop, float scale, float pageWidth)
    {
        if (piece.Labels.Count == 0 && piece.SongBar == 0)
        {
            return;
        }

        using var font = new SKFont(SheetFonts.FindTypeface([TextFamily], bold: true, italic: false), LabelSize);
        using var textPaint = new SKPaint { IsAntialias = true, Color = SKColors.Black };
        using var boxPaint = new SKPaint { IsAntialias = true, Color = SKColors.Black, StrokeWidth = 0.6f, Style = SKPaintStyle.Stroke };
        float boxTop = bandTop + 1;
        float baseline = boxTop + LabelBoxHeight - LabelPadding - 0.5f;
        if (piece.SongBar > 0)
        {
            // The song's number of the line's first bar, at the line's left edge like a printed score's bar numbers.
            letters.Draw(canvas, LineNumberOf(piece), SideMargin, baseline, SKTextAlign.Left, font, textPaint);
        }

        foreach (var mark in PlaceBandMarks(piece, scale, pageWidth))
        {
            if (mark.IsBoxed)
            {
                canvas.DrawRect(mark.Left, boxTop, mark.Width, LabelBoxHeight, boxPaint);
            }

            letters.Draw(canvas, mark.Text, mark.Left + PaddingOf(mark.IsBoxed), baseline, SKTextAlign.Left, font, textPaint);
        }
    }

    private static string LineNumberOf(SheetPiece piece) => piece.SongBar.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static float PaddingOf(bool isBoxed) => isBoxed ? LabelPadding : 0;

    /// <summary>
    /// Where the later bar numbers and the section names of a line stand: each at its bar or behind the one before it. When the last one would
    /// pass the right margin they move left, and only when they cannot all stand side by side the longest names are cut.
    /// </summary>
    internal static List<BandMark> PlaceBandMarks(SheetPiece piece, float scale, float pageWidth)
    {
        using var font = new SKFont(SheetFonts.FindTypeface([TextFamily], bold: true, italic: false), LabelSize);
        float firstFreeX = piece.SongBar > 0 ? SideMargin + SheetFonts.MeasureText(LineNumberOf(piece), font) + LabelGap : SideMargin;
        float rightEnd = pageWidth - SideMargin;

        // At one bar its number comes before its section name (the sort keeps the order of equal places).
        var numbers = piece.BarNumbers.Select(mark => (mark.X, Text: mark.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), IsBoxed: false, IsName: false));
        var names = piece.Labels.Select(label => (label.X, label.Text, label.IsBoxed, IsName: true));
        var wanted = numbers.Concat(names).OrderBy(mark => mark.X).ToList();
        var marks = wanted.Select(mark => new BandMark(mark.Text, mark.IsBoxed,
            SideMargin + (float)mark.X * scale, SheetFonts.MeasureText(mark.Text, font) + 2 * PaddingOf(mark.IsBoxed))).ToList();

        CutLongestNames(marks, wanted.Select(mark => mark.IsName).ToList(), rightEnd - firstFreeX, font);
        for (int index = 0; index < marks.Count; index++)
        {
            float free = index == 0 ? firstFreeX : marks[index - 1].Left + marks[index - 1].Width + LabelGap;
            marks[index] = marks[index] with { Left = Math.Max(marks[index].Left, free) };
        }

        float limit = rightEnd;
        for (int index = marks.Count - 1; index >= 0; index--)
        {
            marks[index] = marks[index] with { Left = Math.Min(marks[index].Left, limit - marks[index].Width) };
            limit = marks[index].Left - LabelGap;
        }

        return marks;
    }

    /// <summary>Shortens the widest name, again and again, until all fit into the room, so a short name is never cut while a longer one stands.</summary>
    private static void CutLongestNames(List<BandMark> marks, List<bool> isName, float room, SKFont font)
    {
        while (marks.Sum(mark => mark.Width + LabelGap) - LabelGap > room)
        {
            var names = Enumerable.Range(0, marks.Count).Where(index => isName[index]).ToList();
            if (names.Count == 0)
            {
                return;
            }

            int widest = names.MaxBy(index => marks[index].Width);
            var mark = marks[widest];
            string whole = mark.Text.EndsWith(Ellipsis, StringComparison.Ordinal) ? mark.Text : mark.Text + Ellipsis;
            float padding = 2 * PaddingOf(mark.IsBoxed);
            string cut = CutToWidth(whole, mark.Width - padding - 0.5f, font);
            if (cut == mark.Text)
            {
                return;
            }

            marks[widest] = mark with { Text = cut, Width = SheetFonts.MeasureText(cut, font) + padding };
        }
    }

    private static string DemoLineOf(bool? isDemo) => isDemo ?? ProductInfo.IsDemo ? DemoLimits.SheetLine : "";

    /// <summary>The page number and, in the Demo, its line below it. That line is in the bottom margin, so the room for the music stays the same.</summary>
    private static void DrawFooter(SKCanvas canvas, SheetText letters, string text, string demoLine, SKSize size)
    {
        using var font = new SKFont(SheetFonts.FindTypeface([TextFamily], bold: false, italic: false), SmallSize);
        using var paint = new SKPaint { IsAntialias = true, Color = SKColors.Black };
        letters.Draw(canvas, text, size.Width / 2, size.Height - BottomMargin, SKTextAlign.Center, font, paint);
        letters.Draw(canvas, demoLine, size.Width / 2, size.Height - BottomMargin + SmallSize * LineSpacing, SKTextAlign.Center, font, paint);
    }
}
