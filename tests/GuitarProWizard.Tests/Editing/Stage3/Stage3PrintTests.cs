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
}
