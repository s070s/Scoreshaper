using GuitarProWizard.Core.Settings;
using SkiaSharp;

namespace GuitarProWizard.Core.Sheets;

/// <summary>The heading of a sheet: the song title, the part line and a details line (each may be empty).</summary>
public sealed record SheetHeading(string Title, string PartLine, string DetailsLine);

/// <summary>The title's lines and the font size (in points) they are drawn at.</summary>
public sealed record TitleLayout(IReadOnlyList<string> Lines, float Size);

/// <summary>A finished sheet: the PDF bytes and its number of pages.</summary>
public sealed record SheetFile(byte[] Bytes, int PageCount);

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
    private const float LabelBoxHeight = 11;
    private const float LabelPadding = 2.5f;
    private const float LabelGap = 4;

    private const float TitleSize = 16;
    private const float SmallestTitleSize = 11;
    private const float TitleSizeStep = 1;
    private const int MostTitleLines = 2;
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
            if (font.MeasureText(candidate) <= maxWidth)
            {
                current = candidate;
                continue;
            }

            if (current.Length > 0)
            {
                lines.Add(current);
            }

            current = word;
            while (font.MeasureText(current) > maxWidth)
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
        while (count < text.Length && font.MeasureText(text[..(count + 1)]) <= maxWidth)
        {
            count++;
        }

        // Never split a letter that is written as two characters (emoji and rare symbols).
        bool splitsPair = count < text.Length && char.IsHighSurrogate(text[count - 1]);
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
        while (text.Length > 0 && font.MeasureText(text + Ellipsis) > maxWidth)
        {
            text = text[..^1];
        }

        if (text.Length > 0 && char.IsHighSurrogate(text[^1]))
        {
            text = text[..^1];
        }

        return text.TrimEnd() + Ellipsis;
    }

    /// <param name="drawingScale">Points per alphaTab drawing unit at the chosen note size (each piece's Size scales it further).</param>
    public static SheetFile Write(SheetDrawing drawing, SheetHeading heading, PaperSize paper, double drawingScale)
    {
        var size = PageSize(paper);
        var pages = PlanPages(drawing, heading, size, drawingScale);

        using var stream = new MemoryStream();
        // No dates in the file: the same part always gives the same bytes.
        var metadata = new SKDocumentPdfMetadata
        {
            Title = string.Join(" – ", new[] { heading.Title, heading.PartLine }.Where(text => text.Length > 0)),
            Creator = Settings.ProductInfo.Name,
            Producer = Settings.ProductInfo.Name,
            Creation = null,
            Modified = null,
        };
        using (var document = SKDocument.CreatePdf(stream, metadata))
        {
            for (int pageIndex = 0; pageIndex < pages.Count; pageIndex++)
            {
                var canvas = document.BeginPage(size.Width, size.Height);
                DrawPage(canvas, drawing, heading, size, pages, pageIndex, drawingScale);
                document.EndPage();
            }

            document.Close();
        }

        return new SheetFile(stream.ToArray(), pages.Count);
    }

    /// <summary>One page as a PNG picture (for checking the look; the PDF is drawn by the same code).</summary>
    public static byte[] PreviewPage(SheetDrawing drawing, SheetHeading heading, PaperSize paper, double drawingScale, int pageIndex, float dotsPerInch)
    {
        var size = PageSize(paper);
        var pages = PlanPages(drawing, heading, size, drawingScale);
        float zoom = dotsPerInch / 72f;
        using var surface = SKSurface.Create(new SKImageInfo((int)(size.Width * zoom), (int)(size.Height * zoom)));
        surface.Canvas.Clear(SKColors.White);
        surface.Canvas.Scale(zoom);
        DrawPage(surface.Canvas, drawing, heading, size, pages, Math.Min(pageIndex, pages.Count - 1), drawingScale);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static List<List<PiecePlacement>> PlanPages(SheetDrawing drawing, SheetHeading heading, SKSize size, double drawingScale)
    {
        float firstHeadingHeight = FirstPageHeadingHeight(heading, size.Width - 2 * SideMargin);
        float otherHeadingHeight = SmallSize * LineSpacing + GapBelowHeading;
        float pageSpace = size.Height - TopMargin - BottomMargin - FooterHeight;
        var heights = drawing.Pieces.Select(piece => piece.Height * PieceScale(piece, drawingScale) + BandHeight(piece)).ToList();
        return PagePlanner.Plan(heights, pageSpace - firstHeadingHeight, pageSpace - otherHeadingHeight, MostExtraGap);
    }

    private static void DrawPage(SKCanvas canvas, SheetDrawing drawing, SheetHeading heading, SKSize size, List<List<PiecePlacement>> pages, int pageIndex, double drawingScale)
    {
        using var letters = new SheetText();
        float headingHeight = pageIndex == 0 ? DrawFirstHeading(canvas, letters, heading, size) : DrawOtherHeading(canvas, letters, heading, size);
        DrawPieces(canvas, letters, drawing.Pieces, pages[pageIndex], TopMargin + headingHeight, drawingScale);
        DrawFooter(canvas, letters, $"Page {pageIndex + 1} of {pages.Count}", size);
    }

    private static float FirstPageHeadingHeight(SheetHeading heading, float musicWidth)
    {
        int smallLines = new[] { heading.PartLine, heading.DetailsLine }.Count(text => text.Length > 0);
        var title = LayOutTitle(heading.Title, musicWidth);
        return title.Size * LineSpacing * title.Lines.Count + smallLines * LineSize * LineSpacing + GapBelowHeading;
    }

    /// <summary>Title in bold, centred; the part and details lines below it. Returns the height used.</summary>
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
            foreach (string line in new[] { heading.PartLine, heading.DetailsLine }.Where(text => text.Length > 0))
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
        if (font.MeasureText(text) > maxWidth)
        {
            text = CutToWidth(text + Ellipsis, maxWidth, font);
        }

        letters.Draw(canvas, text, SideMargin, baseline, SKTextAlign.Left, font, paint);
        using var rule = new SKPaint { IsAntialias = true, Color = SKColors.Black, StrokeWidth = 0.5f, Style = SKPaintStyle.Stroke };
        float ruleY = baseline + 3;
        canvas.DrawLine(SideMargin, ruleY, size.Width - SideMargin, ruleY, rule);
        return SmallSize * LineSpacing + GapBelowHeading;
    }

    private static void DrawPieces(SKCanvas canvas, SheetText letters, IReadOnlyList<SheetPiece> pieces, List<PiecePlacement> placements, float musicTop, double drawingScale)
    {
        foreach (var placement in placements)
        {
            var piece = pieces[placement.Piece];
            float top = musicTop + (float)placement.Top;
            float scale = (float)(PieceScale(piece, drawingScale) * placement.Scale);
            DrawSectionLabels(canvas, letters, piece.Labels, top, scale);
            canvas.Save();
            canvas.Translate(SideMargin, top + BandHeight(piece));
            canvas.Scale(scale);
            canvas.DrawPicture(piece.Picture);
            canvas.Restore();
        }
    }

    /// <summary>Points per alphaTab drawing unit for this piece (the tuning may be larger than smaller-drawn music).</summary>
    private static double PieceScale(SheetPiece piece, double drawingScale) => drawingScale * piece.Size;

    /// <summary>Lines that start a section get a band above them for the section names.</summary>
    private static float BandHeight(SheetPiece piece) => piece.Labels.Count > 0 ? LabelBandHeight : 0;

    /// <summary>
    /// Section names in bold in a thin box above their bars, like rehearsal marks in printed scores; a name never
    /// covers the one before it.
    /// </summary>
    private static void DrawSectionLabels(SKCanvas canvas, SheetText letters, IReadOnlyList<SectionLabel> labels, float bandTop, float scale)
    {
        if (labels.Count == 0)
        {
            return;
        }

        using var font = new SKFont(SheetFonts.FindTypeface([TextFamily], bold: true, italic: false), LabelSize);
        using var textPaint = new SKPaint { IsAntialias = true, Color = SKColors.Black };
        using var boxPaint = new SKPaint { IsAntialias = true, Color = SKColors.Black, StrokeWidth = 0.6f, Style = SKPaintStyle.Stroke };
        float boxTop = bandTop + 1;
        float firstFreeX = SideMargin;
        foreach (var label in labels)
        {
            float left = Math.Max(SideMargin + (float)label.X * scale, firstFreeX);
            float boxWidth = font.MeasureText(label.Text, textPaint) + 2 * LabelPadding;
            canvas.DrawRect(left, boxTop, boxWidth, LabelBoxHeight, boxPaint);
            float baseline = boxTop + LabelBoxHeight - LabelPadding - 0.5f;
            letters.Draw(canvas, label.Text, left + LabelPadding, baseline, SKTextAlign.Left, font, textPaint);
            firstFreeX = left + boxWidth + LabelGap;
        }
    }

    private static void DrawFooter(SKCanvas canvas, SheetText letters, string text, SKSize size)
    {
        using var font = new SKFont(SheetFonts.FindTypeface([TextFamily], bold: false, italic: false), SmallSize);
        using var paint = new SKPaint { IsAntialias = true, Color = SKColors.Black };
        letters.Draw(canvas, text, size.Width / 2, size.Height - BottomMargin, SKTextAlign.Center, font, paint);
    }
}
