using System.Text.RegularExpressions;
using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Tests.Tracks;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>The Export window's work (File menu): Guitar Pro, MIDI, PDF and PNG files of the parts, named by song and part, never over an existing file.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class Stage3ExportTests : IDisposable
{
    private const string Band = "\\title \"Band\" . \\track \"Guitar\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | "
        + "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 2.3 0.3 | 0.4 3.4 2.3 0.3 | 0.4 3.4 2.3 0.3 | 0.4 3.4 2.3 0.3 |";

    private readonly TempFolder folder = new("export");
    private readonly string output;

    public Stage3ExportTests()
    {
        SongParts.Store = new PartStore(folder.Path);
        output = Directory.CreateDirectory(Path.Combine(folder.Path, "out")).FullName;
    }

    public void Dispose() => folder.Dispose();

    private static SongSaver Saver(bool isDemo = false) => new(path => { File.Delete(path); return ""; }, _ => true, null, isDemo);

    private static Score Song() => TestSongs.FromAlphaTex(Band);

    private static SongPart BassPart(Score score)
    {
        Assert.Equal("", SongParts.Add(score, "Bass line", out var part));
        Assert.Equal("", SongParts.SetTrack(part!, score.Tracks[0], false));
        return part!;
    }

    private ExportRequest Request(ExportFormat format, params SongPart?[] parts) => new(format, output, "Band", parts.Length == 0 ? [null] : parts);

    private static ExportResult Run(Score score, ExportRequest request, IReadOnlyList<SelectedItem>? selection = null, SongSaver? saver = null) =>
        EditorExport.Run(score, selection ?? [], request, new SheetSettings(), saver ?? Saver());

    private static NoteMark MarkOn(Score score, int track, int bar)
    {
        var note = score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[0].Notes[0];
        return new NoteMark(track, bar, (int)note.Beat.PlaybackStart, (int)note.RealValue, (int)note.String, Sure: false, HeardAsPitch: (int)note.RealValue, AfterBend: false);
    }

    private static AudioCheck TwoUnsure(Score score) => new(Checked: false, [MarkOn(score, 0, 0), MarkOn(score, 1, 2)]);

    private const string TwoUncheckedSentence = "2 notes in it are still unchecked, and this file cannot show that. A run will use it.";

    private static ExportResult RunUnsure(Score score, ExportRequest request, AudioCheck check) =>
        EditorExport.Run(score, [], request, new SheetSettings(), Saver(), check);

    [Theory]
    [InlineData(259, true)]
    [InlineData(260, false)]
    public void APdfWhosePathIsLongerThan259Letters_IsNotExported(int letters, bool isWritten)
    {
        string name = new('a', letters - output.Length - 1 - " - All tracks.pdf".Length);

        var result = Run(Song(), new ExportRequest(ExportFormat.Pdf, output, name, [null]));

        Assert.Equal(isWritten, result.Problem.Length == 0);
        Assert.Equal(isWritten ? 1 : 0, Directory.GetFiles(output).Length);
        Assert.Equal(!isWritten, result.Problem.Contains("longer than 259 characters", StringComparison.Ordinal));
    }

    [Fact]
    public void OneLongNameAmongThePlannedFiles_RefusesThemAll()
    {
        string name = new('a', 259 - output.Length - 1 - " - All tracks - 9.png".Length);
        string ninth = Path.Combine(output, name + " - All tracks - 9.png");
        string tenth = Path.Combine(output, name + " - All tracks - 10.png");

        Assert.Equal("", EditorExport.PathProblem([ninth]));
        Assert.EndsWith("Nothing was exported.", EditorExport.PathProblem([ninth, tenth]));
        var tracks = EditorAudioExport.Plan(output, name, eachTrack: true, [(0, "G"), (1, new string('t', 62))]);
        Assert.NotEqual("", EditorExport.PathProblem(tracks.Select(file => file.Path)));
    }

    [Fact]
    public void Export_GuitarProKeepsTheUnsureNotesOfTheTracksTheFileHolds()
    {
        var score = Song();
        var bass = BassPart(score);

        var result = RunUnsure(score, Request(ExportFormat.GuitarPro, null, bass), TwoUnsure(score));

        Assert.Equal("", result.Problem);
        Assert.Equal($"{AudioCheckFile.NeedsCheckingStart}2 notes", AudioCheckFile.SkipReason(result.Files[0]));
        Assert.Equal($"{AudioCheckFile.NeedsCheckingStart}1 note", AudioCheckFile.SkipReason(result.Files[1]));
        var mark = Assert.Single(AudioCheckFile.Read(result.Files[1])!.UnsureNotes);
        Assert.Equal((0, 2), (mark.Track, mark.Bar));
    }

    [Fact]
    public void Export_MidiOfAnUncheckedSongSaysSo_AndACheckedSongDoesNot()
    {
        var score = Song();

        var unchecked_ = RunUnsure(score, Request(ExportFormat.Midi), TwoUnsure(score));
        var checked_ = RunUnsure(score, Request(ExportFormat.Midi), new AudioCheck(Checked: true, []));

        Assert.Equal(TwoUncheckedSentence, unchecked_.Warning);
        Assert.Equal("", checked_.Warning);
    }

    [Fact]
    public void Export_MusicXmlOfAnUncheckedSongSaysSo_AndACheckedSongDoesNot()
    {
        var score = Song();

        var unchecked_ = EditorMusicXml.SaveTo(score, Path.Combine(output, "a.musicxml"), isDemo: false, TwoUnsure(score));
        var checked_ = EditorMusicXml.SaveTo(score, Path.Combine(output, "b.musicxml"), isDemo: false, new AudioCheck(Checked: true, []));

        Assert.EndsWith(TwoUncheckedSentence, unchecked_.Warning);
        Assert.DoesNotContain("unchecked", checked_.Warning, StringComparison.Ordinal);
    }

    private string[] OutputNames() => [.. Directory.GetFiles(output).Select(path => Path.GetFileName(path)).Order()];

    private static List<string> BookmarkTitlesOf(byte[] bytes) =>
        [.. Regex.Matches(System.Text.Encoding.Latin1.GetString(bytes), @"/Title\s*<([0-9A-Fa-f]+)>").Select(match => match.Groups[1].Value)];

    [Fact]
    public void Pdf_OnePart_WritesOneFileNamedSongAndPart_AndATakenNameGetsANumber()
    {
        var score = Song();
        var part = BassPart(score);

        var first = Run(score, Request(ExportFormat.Pdf, part));
        var second = Run(score, Request(ExportFormat.Pdf, part));

        Assert.Equal("", first.Problem);
        Assert.Equal(["Band - Bass line (2).pdf", "Band - Bass line.pdf"], OutputNames());
        Assert.Equal(Path.Combine(output, "Band - Bass line.pdf"), first.Files.Single());
        Assert.Equal(Path.Combine(output, "Band - Bass line (2).pdf"), second.Files.Single());
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(first.Files[0]), 0, 4));
        Assert.Equal("Exported Band - Bass line.pdf.", EditorExport.DoneLine(first.Files));
    }

    [Fact]
    public void Png_HoldsItsDotsPerInch_RightAfterTheHeader()
    {
        var result = Run(Song(), Request(ExportFormat.Png) with { PictureResolution = 300 });

        byte[] bytes = File.ReadAllBytes(result.Files[0]);
        Assert.Equal("pHYs", System.Text.Encoding.ASCII.GetString(bytes, 37, 4));
    }

    [Fact]
    public void Pdf_OnePdfPerPart_AndOnePdfWithAllParts_GiveOneFileEachWayAndABookmarkPerPart()
    {
        var score = Song();
        var part = BassPart(score);

        var apart = Run(score, Request(ExportFormat.Pdf, null, part));
        Assert.Equal(["Band - All tracks.pdf", "Band - Bass line.pdf"], OutputNames());
        Assert.Equal(2, apart.Files.Count);

        var together = Run(score, Request(ExportFormat.Pdf, null, part) with { OnePdfWithAllParts = true });
        Assert.Equal("", together.Problem);
        Assert.Equal(Path.Combine(output, "Band - sheets.pdf"), together.Files.Single());
        Assert.Equal(["All tracks", "Bass line"], BookmarkTitlesOf(File.ReadAllBytes(together.Files[0])).Select(DecodeTitle).ToList());
    }

    private static string DecodeTitle(string hex)
    {
        byte[] bytes = Convert.FromHexString(hex);
        bool isUtf16 = bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF;
        return isUtf16 ? System.Text.Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2) : System.Text.Encoding.Latin1.GetString(bytes);
    }

    [Fact]
    public void BarRange_KeepsTheTempoInEffectAtItsFirstBar()
    {
        const string tempoSong = "\\title \"T\" \\tempo 100 . \\track \"G\" :4 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | \\tempo 140 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 |";
        var score = ScoreReader.ImportAlphaTex(tempoSong);

        double TempoAtStartOfRange(int first, int last)
        {
            var printed = ScoreReader.Load(SongParts.PrintableBytes(score, null, (first, last)));
            return BarInfoReader.TempoSetAtStart(printed.MasterBars[0]) ?? double.NaN;
        }

        Assert.Equal(100, TempoAtStartOfRange(2, 3));
        Assert.Equal(140, TempoAtStartOfRange(3, 4));
        Assert.Equal(140, TempoAtStartOfRange(4, 5));
        Assert.Equal(100, TempoAtStartOfRange(1, 5));
    }

    [Fact]
    public void Pdf_BarRangeAndSelection_PrintOnlyThoseBars_AndWrongBarsAreRefused()
    {
        var score = Song();

        Assert.Equal(2, ScoreReader.Load(SongParts.PrintableBytes(score, null, (2, 3))).MasterBars.Count);
        Assert.Equal(4, score.MasterBars.Count);

        var range = Run(score, Request(ExportFormat.Pdf) with { Range = ExportRange.BarRange, FirstBar = 2, LastBar = 3 });
        Assert.Equal("", range.Problem);
        Assert.Single(range.Files);

        var selected = new[] { new SelectedItem(new BeatPosition(0, 0, 1, 0, 0), null), new SelectedItem(new BeatPosition(0, 0, 2, 0, 1), null) };
        var selection = Run(score, Request(ExportFormat.Pdf) with { Range = ExportRange.Selection }, selected);
        Assert.Equal("", selection.Problem);

        var empty = Run(score, Request(ExportFormat.Pdf) with { Range = ExportRange.Selection });
        Assert.Equal("Select notes or bars first, or choose all bars.", empty.Problem);

        var backwards = Run(score, Request(ExportFormat.Pdf) with { Range = ExportRange.BarRange, FirstBar = 3, LastBar = 2 });
        Assert.Equal("Choose bars from 1 to 4, with the first bar before the last.", backwards.Problem);
        Assert.Equal("Choose bars from 1 to 4, with the first bar before the last.", Run(score, Request(ExportFormat.Pdf) with { Range = ExportRange.BarRange, FirstBar = 1, LastBar = 5 }).Problem);
        Assert.Equal(2, OutputNames().Length);
    }

    [Fact]
    public void Png_OneFilePerPage_SizedByTheResolution_BlackOnWhite_AndANumberedSetWhenTaken()
    {
        var score = Song();

        var first = Run(score, Request(ExportFormat.Png) with { PictureResolution = 150 });
        var second = Run(score, Request(ExportFormat.Png) with { PictureResolution = 72 });

        Assert.Equal("", first.Problem);
        Assert.Equal(["Band - All tracks - 1.png", "Band - All tracks (2) - 1.png"], OutputNames());
        var wide = SKBitmap.Decode(first.Files[0]);
        var narrow = SKBitmap.Decode(second.Files[0]);
        var page = SheetPdfWriter.PageSize(PaperSize.A4);
        Assert.Equal((int)(page.Width * 150 / 72f), wide.Width);
        Assert.Equal((int)(page.Width), narrow.Width);
        Assert.Equal(SKColors.White, wide.GetPixel(2, 2));
        Assert.Equal(SKColors.White, wide.GetPixel(wide.Width - 3, wide.Height - 3));
        Assert.Contains(Enumerable.Range(0, wide.Height).SelectMany(y => Enumerable.Range(0, wide.Width).Select(x => wide.GetPixel(x, y))), color => color.Red < 60 && color.Green < 60 && color.Blue < 60);
    }

    [Fact]
    public void Png_ManyPages_NumberThePagesFromOne()
    {
        var score = TestSongs.FromAlphaTex("\\title \"Long\" . \\track \"Guitar\" :4 " + string.Join(" | ", Enumerable.Repeat("5.6 6.6 7.6 8.6", 160)) + " |");
        var request = new ExportRequest(ExportFormat.Png, output, "Long", [null], PictureResolution: 72);

        var result = Run(score, request);

        Assert.Equal("", result.Problem);
        Assert.True(result.Files.Count >= 2);
        Assert.Equal([.. Enumerable.Range(1, result.Files.Count).Select(page => $"Long - All tracks - {page}.png").Order()], OutputNames());
    }

    [Fact]
    public void WriteAll_OneFileFails_TheFilesOfTheExportAreRemovedAndTheFolderIsNamed()
    {
        string missing = Path.Combine(output, "gone");
        var files = new List<(string Path, byte[] Bytes)> { (Path.Combine(output, "a.pdf"), [1, 2, 3]), (Path.Combine(missing, "b.pdf"), [4]) };

        var result = EditorExport.WriteAll(files, output, "PDF");

        Assert.Contains($"The PDF could not be written to {output}", result.Problem);
        Assert.EndsWith("Nothing was exported.", result.Problem);
        Assert.Empty(result.Files);
        Assert.Empty(Directory.GetFileSystemEntries(output));
    }

    [Fact]
    public void GuitarProAndMidi_OneFilePerPart_HoldOnlyThePartsTracks()
    {
        var score = Song();
        var part = BassPart(score);

        var guitarPro = Run(score, Request(ExportFormat.GuitarPro, null, part));
        var midi = Run(score, Request(ExportFormat.Midi, part));

        Assert.Equal("", guitarPro.Problem);
        Assert.Equal(["Band - All tracks.gp", "Band - Bass line.gp", "Band - Bass line.mid"], OutputNames());
        Assert.Equal(["Guitar", "Bass"], ScoreReader.Load(File.ReadAllBytes(guitarPro.Files[0])).Tracks.Select(track => track.Name));
        Assert.Equal(["Bass"], ScoreReader.Load(File.ReadAllBytes(guitarPro.Files[1])).Tracks.Select(track => track.Name));
        Assert.Equal("MThd", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(midi.Files[0]), 0, 4));
        Assert.Equal(2, score.Tracks.Count);
    }

    [Fact]
    public void Export_DemoMissingFolderOrNoPart_RefusesInOneSentenceAndWritesNothing()
    {
        var score = Song();

        Assert.Equal(EditorExport.DemoLine, Run(score, Request(ExportFormat.Pdf), saver: Saver(isDemo: true)).Problem);
        Assert.Equal("The folder is not there. Choose a folder that exists.", Run(score, Request(ExportFormat.Pdf) with { Folder = Path.Combine(output, "nowhere") }).Problem);
        Assert.Equal("Tick at least one part to export.", Run(score, new ExportRequest(ExportFormat.Pdf, output, "Band", [])).Problem);
        Assert.Empty(OutputNames());
    }

    [Fact]
    public void Menu_FileHasExport_OnWhenASongCanBeSaved_OffInTheDemo()
    {
        var state = new EditorMenuState(true, true, true, true, true, true, true, true, true);
        var export = EditorMenuBar.Menus.Single(menu => menu.Title == "File").Lines.Single(item => item.Setting == MenuSetting.ExportWindow);

        Assert.Equal("Export…", export.Label);
        Assert.Null(export.Action);
        Assert.True(EditorMenuBar.IsEnabled(export, state));
        Assert.False(EditorMenuBar.IsEnabled(export, state with { CanSave = false }));
        Assert.False(EditorMenuBar.IsEnabled(export, state with { HasSong = false }));
    }

    [Fact]
    public void BarRange_WithHeldNotesAndASlurAtItsEdges_IsPrinted_AndTheSongStays()
    {
        // Bar 2 is held from bar 1 and into bar 3; a slur goes from the last beat of bar 2 to the next one.
        var score = ScoreReader.ImportAlphaTex("\\title \"T\" . \\track \"G\" :4 1.6 1.6 1.6 1.6 | -.6 2.6 2.6 2.6 | -.6 3.6 3.6 3.6 |");
        score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[3].IsLegatoOrigin = true;
        var before = EditTestHelper.SavedContent(score);

        var printed = ScoreReader.Load(SongParts.PrintableBytes(score, null, (2, 2)));

        var beats = printed.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(1, beats[0].Notes[0].Fret);
        Assert.False(beats[0].Notes[0].IsTieDestination);
        Assert.False(beats[^1].IsLegatoOrigin);
        foreach (var format in new[] { ExportFormat.Pdf, ExportFormat.Png })
        {
            Assert.Equal("", Run(score, Request(format) with { Range = ExportRange.BarRange, FirstBar = 2, LastBar = 2 }).Problem);
        }

        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ACutThatIsRefused_KeepsItsOwnSentence()
    {
        var refusal = Assert.Throws<InvalidDataException>(() => SongParts.PrintableBytes(Song(), null, (1, -1)));

        Assert.Equal("The song has bars 1 to 4.", refusal.Message);
    }


    [Theory]
    [InlineData("Band - Guitar", 0, "Band - Guitar (2)")]
    [InlineData("Band - Guitar 2", 0, "Band - Guitar 2 (2)")]
    [InlineData("Band - Guitar", 2, "Band - Guitar (2)")]
    public void ATakenName_GetsItsNumberInBrackets_UnlikeThePartOfASecondGuitar(string baseName, int pageCount, string expected)
    {
        string[] taken = ["Band - Guitar.pdf", "Band - Guitar 2.pdf", "Band - Guitar - 1.pdf"];
        foreach (string name in taken)
        {
            File.WriteAllText(Path.Combine(output, name), "taken");
        }

        Assert.Equal(expected, EditorExport.FreeName(output, baseName, ".pdf", pageCount));
    }
    [Fact]
    public void Export_TwoPartsWithOneCleanedName_MakeTwoFiles()
    {
        var score = Song();
        Assert.Equal("", SongParts.Add(score, "Lead/1", out var first));
        Assert.Equal("", SongParts.SetTrack(first!, score.Tracks[0], false));
        Assert.Equal("", SongParts.Add(score, "Lead?1", out var second));
        Assert.Equal("", SongParts.SetTrack(second!, score.Tracks[0], false));

        var result = Run(score, Request(ExportFormat.Pdf, first, second));

        Assert.Equal("", result.Problem);
        Assert.Equal(["Band - Lead_1 (2).pdf", "Band - Lead_1.pdf"], OutputNames());
    }

    [Fact]
    public void Sheets_OfSomeBars_SayTheBarsInTheirNames()
    {
        var score = Song();
        var request = Request(ExportFormat.Pdf) with { Range = ExportRange.BarRange, FirstBar = 2, LastBar = 3 };

        Assert.Equal("Band - All tracks - bars 2-3.pdf", Path.GetFileName(Assert.Single(Run(score, request).Files)));
        Assert.Equal("Band - All tracks - bars 2-3 (2).pdf", Path.GetFileName(Assert.Single(Run(score, request).Files)));
        Assert.Equal("Band - sheets - bars 2-3.pdf", Path.GetFileName(Assert.Single(Run(score, request with { OnePdfWithAllParts = true }).Files)));
        var picture = Run(score, request with { Format = ExportFormat.Png });
        Assert.StartsWith("Band - All tracks - bars 2-3", Path.GetFileName(picture.Files[0]));
    }

    [Fact]
    public void HiddenTracksWithoutAPart_GiveTheLineOfTheWindows_AndAPartOnTheScreenIsTheOnlyTick()
    {
        var score = Song();
        Assert.Equal("", PartTicks.HiddenTracksLine(score, [0, 1]));
        Assert.StartsWith("Hidden tracks are included.", PartTicks.HiddenTracksLine(score, [0]));

        var part = BassPart(score);
        var onScreen = PartTicks.PartOnScreen(score, [1]);
        var ticks = new PartTicks([SongParts.AllTracksName], onScreen);

        Assert.Equal("", PartTicks.HiddenTracksLine(score, [1]));
        Assert.True(ticks.IsTicked(part.Name));
        Assert.False(ticks.IsTicked(SongParts.AllTracksName));
        Assert.Null(PartTicks.PartOnScreen(score, [0, 1]));
        Assert.True(new PartTicks([SongParts.AllTracksName], null).IsTicked(SongParts.AllTracksName));
    }

}
