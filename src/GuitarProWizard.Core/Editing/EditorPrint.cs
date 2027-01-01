using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Editing;

/// <summary>What the Print window asks for. A null part is All tracks. The bars are 1-based, first to last, and only count for <see cref="ExportRange.BarRange"/>.</summary>
public sealed record PrintRequest(IReadOnlyList<SongPart?> Parts, ExportRange Range = ExportRange.AllBars, int FirstBar = 1, int LastBar = 1)
{
    /// <summary>The song's file name, for the heading and the print job of a song without a title; "" for a song that has no file.</summary>
    public string SongName { get; init; } = "";
}

/// <summary>One page to print: a picture of the sheet page, with the part it belongs to and its place in that part.</summary>
public sealed record PrintPage(string PartName, int PageNumber, int PageCount, byte[] Picture);

/// <summary>What Print made: the plain sentence of why nothing can be printed, or the pages in print order. The page width and height are the paper in points (72 to the inch).</summary>
public sealed record PrintJob(string Problem, string Title, IReadOnlyList<PrintPage> Pages, float PageWidth = 0, float PageHeight = 0, bool WasStopped = false);

/// <summary>
/// The pages File > Print… sends to the Windows print dialog: the same sheet the Export window makes (<see cref="SongParts.PrintedSheet"/>: parts, bars
/// per line, bar numbers, concert pitch), one picture per page, the parts one after the other. The printer call itself lives in the App; this part has no
/// printer in it, so a test can check the pages. The last choice (parts, which bars) is remembered with <see cref="Remember"/> and <see cref="Recall"/>.
/// </summary>
public static class EditorPrint
{
    /// <summary>The id the choice is kept under in the tool settings file.</summary>
    public const string SettingsId = "print";

    public const string DemoLine = "The Demo does not print songs. The full version prints the song's parts.";

    /// <summary>Dots per inch of the page pictures: sharp on paper.</summary>
    public const int Resolution = 300;

    private const string PartsKey = "parts";
    private const string RangeKey = "range";
    private const char PartSeparator = '\n';

    /// <summary>
    /// Makes the pages. <paramref name="show"/> is told each page before it is made; after <paramref name="cancel"/> no pages are given
    /// (<see cref="PrintJob.WasStopped"/>).
    /// </summary>
    public static PrintJob Make(Score score, IReadOnlyList<SelectedItem> selection, PrintRequest request, SheetSettings sheet, bool isDemo,
        Action<string>? show = null, CancellationToken cancel = default)
    {
        if (isDemo)
        {
            return Failed(DemoLine);
        }

        string problem = Check(score, selection, request, out var bars);
        if (problem.Length > 0)
        {
            return Failed(problem);
        }

        try
        {
            var size = SheetPdfWriter.PageSize(sheet.Paper);
            var pages = PagesOfParts(score, request, sheet, bars, show, cancel);
            return new PrintJob("", SongParts.TitleOr(score, request.SongName), pages, size.Width, size.Height);
        }
        catch (OperationCanceledException)
        {
            return new PrintJob("", "", [], WasStopped: true);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            return Failed($"{ErrorText.Describe(error, "The sheet could not be made", ErrorText.TryAgainOrSupport)} Nothing was printed.");
        }
    }

    /// <summary>"" when the choice of the Print window can be printed (<paramref name="bars"/> as <see cref="EditorExport.CheckBars"/> gives them), else the sentence that says why not.</summary>
    public static string Check(Score score, IReadOnlyList<SelectedItem> selection, PrintRequest request, out (int First, int Last)? bars)
    {
        bars = null;
        if (request.Parts.Count == 0)
        {
            return "Tick at least one part to print.";
        }

        return EditorExport.CheckBars(score, selection, request.Range, request.FirstBar, request.LastBar, out bars);
    }

    private static List<PrintPage> PagesOfParts(Score score, PrintRequest request, SheetSettings sheet, (int First, int Last)? bars,
        Action<string>? show, CancellationToken cancel)
    {
        byte[] songBytes = GuitarProWriter.ToBytes(score);
        // Every sheet first: only then is the number of all pages known.
        var sheets = new List<(SheetHeading Heading, SheetFile Printed)>();
        foreach (var part in request.Parts)
        {
            cancel.ThrowIfCancellationRequested();
            sheets.Add((SongParts.PrintedHeading(score, part, request.SongName), SongParts.PrintedSheet(score, part, sheet, bars, songBytes, request.SongName)));
        }

        double scale = SheetWriter.DrawingScale(sheet);
        int total = sheets.Sum(made => made.Printed.PageCount);
        var pages = new List<PrintPage>();
        foreach (var (heading, printed) in sheets)
        {
            for (int page = 0; page < printed.PageCount; page++)
            {
                show?.Invoke(EditorExport.ProgressLine("page", pages.Count + 1, total));
                cancel.ThrowIfCancellationRequested();
                byte[] picture = SheetPdfWriter.PreviewPage(printed.Drawing!, heading, sheet.Paper, scale, page, Resolution);
                pages.Add(new PrintPage(heading.PartLine, page + 1, printed.PageCount, picture));
            }
        }

        return pages;
    }

    /// <summary>The notice after the Windows print dialog took the pages (it may print fewer: the musician picks the page range there).</summary>
    public const string SentLine = "Sent to the printer.";

    /// <summary>The choice as the tool settings file keeps it: the names of the ticked parts and whether the bars were a range (a selection is not remembered).</summary>
    public static ToolValues Remember(PrintRequest request) => new(new Dictionary<string, string>
    {
        [PartsKey] = string.Join(PartSeparator, request.Parts.Select(part => part?.Name ?? SongParts.AllTracksName)),
        [RangeKey] = request.Range == ExportRange.BarRange ? nameof(ExportRange.BarRange) : nameof(ExportRange.AllBars),
    });

    /// <summary>The names of the parts to tick (All tracks when nothing is remembered; a part that is gone is dropped) and whether the bar range was on.</summary>
    public static (IReadOnlyList<string> PartNames, bool UsesBarRange) Recall(ToolValues? saved, Score score)
    {
        var known = SongParts.Of(score).Select(part => part.Name).Append(SongParts.AllTracksName).ToHashSet();
        var names = saved is not null && saved.Texts.TryGetValue(PartsKey, out string? text)
            ? text.Split(PartSeparator, StringSplitOptions.RemoveEmptyEntries).Where(known.Contains).ToList()
            : [];
        bool usesBarRange = saved is not null && saved.Texts.TryGetValue(RangeKey, out string? range) && range == nameof(ExportRange.BarRange);
        return (names.Count > 0 ? names : [SongParts.AllTracksName], usesBarRange);
    }

    private static PrintJob Failed(string problem) => new(problem, "", []);
}
