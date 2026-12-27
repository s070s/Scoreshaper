using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Tests.Tracks;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>File > Print…: the pages of the parts and bars the musician chose, the Demo rule, the menu line and the remembered choice. The printer call is not tested (no paper).</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class Stage3PrintTests : IDisposable
{
    private const string Band = "\\title \"Band\" . \\track \"Guitar\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | "
        + "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 2.3 0.3 | 0.4 3.4 2.3 0.3 | 0.4 3.4 2.3 0.3 | 0.4 3.4 2.3 0.3 |";

    private readonly TempFolder folder = new("print");

    public Stage3PrintTests() => SongParts.Store = new PartStore(folder.Path);

    public void Dispose() => folder.Dispose();

    private static Score Long() =>
        TestSongs.FromAlphaTex("\\title \"Long\" . \\track \"Guitar\" :4 " + string.Join(" | ", Enumerable.Repeat("5.6 6.6 7.6 8.6", 160)) + " |");

    private static SongPart BassPart(Score score)
    {
        Assert.Equal("", SongParts.Add(score, "Bass line", out var part));
        Assert.Equal("", SongParts.SetTrack(part!, score.Tracks[0], false));
        return part!;
    }

    private static PrintJob Make(Score score, PrintRequest request, IReadOnlyList<SelectedItem>? selection = null, bool isDemo = false) =>
        EditorPrint.Make(score, selection ?? [], request, new SheetSettings(), isDemo);

    [Fact]
    public void Make_AllBars_OnePicturePerPageOfThePartAtPaperSize()
    {
        var score = Long();

        var job = Make(score, new PrintRequest([null]));

        var expectedPages = SongParts.PrintedSheet(score, null, new SheetSettings()).PageCount;
        Assert.Equal("", job.Problem);
        Assert.Equal("Long", job.Title);
        Assert.True(expectedPages >= 2);
        Assert.Equal(expectedPages, job.Pages.Count);
        Assert.Equal(Enumerable.Range(1, expectedPages), job.Pages.Select(page => page.PageNumber));
        Assert.All(job.Pages, page => Assert.Equal(expectedPages, page.PageCount));
        var paper = SheetPdfWriter.PageSize(PaperSize.A4);
        Assert.Equal((paper.Width, paper.Height), (job.PageWidth, job.PageHeight));
        var picture = SKBitmap.Decode(job.Pages[0].Picture);
        Assert.Equal((int)(paper.Width * EditorPrint.Resolution / 72f), picture.Width);
        Assert.Equal(SKColors.White, picture.GetPixel(2, 2));
    }

    [Fact]
    public void Make_TwoParts_PagesOfEachPartInTheOrderTicked()
    {
        var score = TestSongs.FromAlphaTex(Band);
        var part = BassPart(score);

        var job = Make(score, new PrintRequest([part, null]));

        Assert.Equal("", job.Problem);
        Assert.Equal(["Bass line", "All tracks"], job.Pages.Select(page => page.PartName).Distinct());
        Assert.Equal(job.Pages.Count(page => page.PartName == "Bass line"), job.Pages.First(page => page.PartName == "Bass line").PageCount);
    }

    [Fact]
    public void Make_BarRangeAndSelection_PrintOnlyThoseBars()
    {
        var score = Long();
        int allPages = Make(score, new PrintRequest([null])).Pages.Count;

        var range = Make(score, new PrintRequest([null], ExportRange.BarRange, 2, 3));
        var selected = new[] { new SelectedItem(new BeatPosition(0, 0, 1, 0, 0), null), new SelectedItem(new BeatPosition(0, 0, 2, 0, 1), null) };
        var selection = Make(score, new PrintRequest([null], ExportRange.Selection), selected);

        Assert.Equal("", range.Problem);
        Assert.Single(range.Pages);
        Assert.Equal("", selection.Problem);
        Assert.Single(selection.Pages);
        Assert.True(allPages > 1);
    }

    [Fact]
    public void Make_DemoNoPartBadBarsOrEmptySelection_GivesOneSentenceAndNoPages()
    {
        var score = TestSongs.FromAlphaTex(Band);

        Assert.Equal(EditorPrint.DemoLine, Make(score, new PrintRequest([null]), isDemo: true).Problem);
        Assert.Equal("Tick at least one part to print.", Make(score, new PrintRequest([])).Problem);
        Assert.Equal("Choose bars from 1 to 4, with the first bar before the last.", Make(score, new PrintRequest([null], ExportRange.BarRange, 3, 2)).Problem);
        Assert.Equal("Choose bars from 1 to 4, with the first bar before the last.", Make(score, new PrintRequest([null], ExportRange.BarRange, 1, 5)).Problem);
        Assert.Equal("Select notes or bars first, or choose all bars.", Make(score, new PrintRequest([null], ExportRange.Selection)).Problem);
        Assert.All(new[] { Make(score, new PrintRequest([])), Make(score, new PrintRequest([null]), isDemo: true) }, job => Assert.Empty(job.Pages));
    }

    [Theory]
    [InlineData(2, 2, new[] { 2 })]
    [InlineData(1, 2, new[] { 1, 2 })]
    [InlineData(3, 2, new[] { 2, 3 })] // typed the wrong way round
    [InlineData(5, 9, new[] { 3 })] // past the last page
    [InlineData(0, 1, new[] { 1 })]
    public void WithPages_HoldsOnlyTheChosenPages(int first, int last, int[] kept)
    {
        var pages = Enumerable.Range(1, 3).Select(number => new PrintPage("All tracks", number, 3, [])).ToList();
        var job = new PrintJob("", "Long", pages, 595, 842);

        var chosen = job.WithPages(first, last);

        Assert.Equal(kept, chosen.Pages.Select(page => page.PageNumber));
        Assert.Equal(("Long", 595f, 842f), (chosen.Title, chosen.PageWidth, chosen.PageHeight));
    }

    /// <summary>The printer call is in the App, which the tests do not reference: its text is read.</summary>
    [Fact]
    public void SendToPrinter_SendsTheChosenPagesAndCatchesThePrinterErrors()
    {
        var folderAbove = new DirectoryInfo(AppContext.BaseDirectory);
        while (folderAbove is not null && !File.Exists(Path.Combine(folderAbove.FullName, "GuitarProWizard.sln")))
        {
            folderAbove = folderAbove.Parent;
        }

        Assert.NotNull(folderAbove);
        string code = File.ReadAllText(Path.Combine(folderAbove.FullName, "src", "GuitarProWizard.App", "Dialogs.cs"));

        Assert.Contains("PageRangeSelection.UserPages", code);
        Assert.Contains(".WithPages(", code);
        int cancelled = code.IndexOf("catch (PrintingCanceledException)", StringComparison.Ordinal);
        int failed = code.IndexOf("error is PrintSystemException or IOException or InvalidOperationException", StringComparison.Ordinal);
        Assert.True(cancelled >= 0 && failed > cancelled);
        Assert.Contains("PrintPageRange.NotTakenLine", code);
    }

    [Fact]
    public void Menu_FileHasPrint_OnCtrlP_OnWhenASongCanBeSaved_OffInTheDemo()
    {
        var state = new EditorMenuState(true, true, true, true, true, true, true, true, true);
        var print = EditorMenuBar.Menus.Single(menu => menu.Title == "File").Lines.Single(item => item.Action == EditorAction.Print);

        Assert.Equal("Print…", print.Label);
        Assert.Equal("Ctrl+P", print.KeyText);
        Assert.True(EditorMenuBar.IsEnabled(print, state));
        Assert.False(EditorMenuBar.IsEnabled(print, state with { CanSave = false }));
        Assert.False(EditorMenuBar.IsEnabled(print, state with { HasSong = false }));
    }

    [Fact]
    public void Choice_IsRemembered_InTheSettingsFile_AndAGonePartIsDropped()
    {
        var score = TestSongs.FromAlphaTex(Band);
        var part = BassPart(score);
        new ToolSettingsStore(folder.Path).Save(EditorPrint.SettingsId, EditorPrint.Remember(new PrintRequest([part, null], ExportRange.BarRange, 2, 3)));

        var (names, usesBarRange) = EditorPrint.Recall(new ToolSettingsStore(folder.Path).Load(EditorPrint.SettingsId), score);

        Assert.Equal(["Bass line", "All tracks"], names);
        Assert.True(usesBarRange);
        Assert.Equal(["All tracks"], EditorPrint.Recall(new ToolSettingsStore(folder.Path).Load(EditorPrint.SettingsId), TestSongs.FromAlphaTex(Band)).PartNames);
        var nothingSaved = EditorPrint.Recall(null, score);
        Assert.Equal(["All tracks"], nothingSaved.PartNames);
        Assert.False(nothingSaved.UsesBarRange);
        Assert.Equal(["All tracks"], EditorPrint.Recall(EditorPrint.Remember(new PrintRequest([null], ExportRange.Selection)), score).PartNames);
    }

    private const double A4Width = 595.28;
    private const double A4Height = 841.89;

    [Theory]
    [InlineData(A4Width, A4Height, 1.0)]
    [InlineData(595.0, 841.0, 1.0)] // A4 as a printer reports it
    [InlineData(841.89, 1190.55, 1.0)] // A3: never larger
    [InlineData(A4Height, A4Width, 0.707)] // A4 turned to Landscape
    [InlineData(612.0, 792.0, 0.941)] // Letter
    [InlineData(0.0, 0.0, 1.0)] // a printer that names no paper
    public void PlaceOnPaper_KeepsFullSizeOrMakesThePageSmaller_AndCentresIt(double paperWidth, double paperHeight, double scale)
    {
        var (x, y, width, height) = PrintPageRange.PlaceOnPaper(A4Width, A4Height, paperWidth, paperHeight);

        Assert.Equal(scale, width / A4Width, 3);
        Assert.Equal(scale, height / A4Height, 3);
        Assert.Equal((paperWidth > 0 ? paperWidth : A4Width) / 2, x + (width / 2), 2);
        Assert.Equal((paperHeight > 0 ? paperHeight : A4Height) / 2, y + (height / 2), 2);
    }

    // ----- Paper, note size and what each staff shows (R1-U03-001, R1-U03-005) -----

    private const string Melody = "\\title \"T\" . \\track \"Guitar\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    private static float HeightOfPrint(bool notes, bool tab, bool slash = false)
    {
        var score = TestSongs.FromAlphaTex(Melody);
        var staff = score.Tracks[0].Staves[0];
        (staff.ShowStandardNotation, staff.ShowTablature, staff.ShowSlash, staff.ShowNumbered) = (notes, tab, slash, false);
        var printed = SongParts.PrintedSheet(score, null, new SheetSettings { Staves = SheetStaves.TabOnly });
        return (float)printed.Drawing!.Pieces.Sum(piece => piece.Height);
    }

    [Fact]
    public void PrintedSheet_FromTheEditor_ShowsWhatEachStaffShows()
    {
        float both = HeightOfPrint(notes: true, tab: true);
        float notesOnly = HeightOfPrint(notes: true, tab: false);
        float tabOnly = HeightOfPrint(notes: false, tab: true);
        float slashOnly = HeightOfPrint(notes: false, tab: false, slash: true);

        // Show: Tab only of the printed sheets is for Process; the Editor prints each track as it is shown.
        Assert.True(notesOnly < both, $"Notes {notesOnly}, both {both}.");
        Assert.True(tabOnly < both, $"Tab {tabOnly}, both {both}.");
        Assert.True(slashOnly < both, $"Slash {slashOnly}, both {both}.");
        Assert.Equal(notesOnly, HeightOfPrint(notes: false, tab: false));
    }

    [Fact]
    public void Make_WithTheEditorsSheet_UsesThePaperAndNoteSizeOfPrintedSheets()
    {
        var printed = new SheetSettings { Paper = PaperSize.Letter, NoteSize = SheetNoteSize.Large, Staves = SheetStaves.TabOnly };

        var sheet = printed.ForEditor(new EditorSettings());
        var job = EditorPrint.Make(TestSongs.FromAlphaTex(Melody), [], new PrintRequest([null]), sheet, isDemo: false);

        Assert.Equal("", job.Problem);
        Assert.Equal((612f, 792f), (job.PageWidth, job.PageHeight));
        Assert.Equal((PaperSize.Letter, SheetNoteSize.Large, SheetStaves.NotesAndTab), (sheet.Paper, sheet.NoteSize, sheet.Staves));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ForEditor_TakesEmptyBarsStavesAndConcertPitchFromTheView(bool isOn)
    {
        var view = new EditorSettings { MultiBarRests = isOn, HideEmptyStaves = isOn, ConcertPitch = isOn };

        var sheet = new SheetSettings().ForEditor(view);

        Assert.Equal((isOn, isOn, isOn), (sheet.MultiBarRests, sheet.HideEmptyStaves, sheet.ConcertPitch));
    }

    [Fact]
    public void ARun_GivesABanjoTrackTab()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Lesson 3\" \\instrument 105 \\tuning D4 B3 G3 D3 G4 :4 0.1 0.2 0.3 0.4 |");

        SheetRenderer.Draw(score, new SheetSettings(), 800);

        Assert.True(score.Tracks[0].Staves[0].ShowTablature);
        Assert.False(score.Tracks[0].Staves[0].ShowSlash);
    }

    [Fact]
    public void PrintAndExport_AskTheCoreForTheEditorsSheet_AndTheRowsStayOpenWithPdfSheetsOff()
    {
        const string call = "sheetSettings().ForEditor(editorSettings())";
        Assert.Contains(call, AppSource.File("ViewModels", "EditorViewModel.Print.cs"));
        Assert.Contains(call, AppSource.File("ViewModels", "EditorViewModel.Export.cs"));
        string settings = AppSource.File("SettingsPage.xaml");
        Assert.Contains("Description=\"Paper size of the sheets, also for Print and Export in the Editor.\">", settings);
        Assert.Contains("Also for Print and Export in the Editor.\">", settings);
    }
}
