using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Tests.Sheets;

/// <summary>"One PDF per song (all parts)": one extra PDF per song with every part, a new page and a bookmark for each part.</summary>
public sealed class SongPdfTests : IDisposable
{
    private const string SongPdfName = "song - sheets.pdf";

    private readonly TempFolder temp = new("songpdf");
    private readonly string input;
    private readonly string output;

    public SongPdfTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
        // 24 bars: three parts of 8 bars.
        var frets = Enumerable.Range(0, 24).Select(bar => bar % 6).ToArray();
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(frets)));
    }

    public void Dispose() => temp.Dispose();

    private WizardSettings SettingsFor(bool onePdfPerSong, bool makeSheets = true)
    {
        var settings = BuiltInPresets.Create("Every 8 bars");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Sheets.MakeSheets = makeSheets;
        settings.Sheets.OnePdfPerSong = onePdfPerSong;
        return settings;
    }

    private static string TextOf(byte[] bytes) => Encoding.Latin1.GetString(bytes);

    private static int PageCountOf(byte[] bytes) => Regex.Count(TextOf(bytes), @"/Type\s*/Page(?![s\w])");

    /// <summary>The bookmark titles in the order of the outline (each is a UTF-16 text written in hex).</summary>
    private static List<string> BookmarkTitlesOf(byte[] bytes) =>
        Regex.Matches(TextOf(bytes), @"/Title\s*<([0-9A-Fa-f]+)>")
            .Select(match => Encoding.BigEndianUnicode.GetString(Convert.FromHexString(match.Groups[1].Value)).TrimStart('﻿'))
            .ToList();

    /// <summary>The page object numbers the bookmarks point to, in the order of the bookmarks.</summary>
    private static List<int> BookmarkPagesOf(byte[] bytes) =>
        Regex.Matches(TextOf(bytes), @"/Dest\s*\[\s*(\d+)\s+0\s+R")
            .Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))
            .ToList();

    private static async Task<FileReport> RunAsync(WizardSettings settings)
    {
        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        return result.Files.Single();
    }

    [Fact]
    public async Task OptionOn_GivesThePartPdfsAndOneSongPdfWithEveryPartInOrder()
    {
        var song = await RunAsync(SettingsFor(onePdfPerSong: true));

        string songPdfPath = Path.Combine(output, "song", SongPdfName);
        Assert.Equal(FileStatus.Success, song.Status);
        Assert.Equal(songPdfPath, song.SongSheet);
        byte[] songPdf = File.ReadAllBytes(songPdfPath);
        var partPdfs = song.Parts.Select(part => part.Outputs.Single(path => path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))).ToList();
        Assert.Equal(3, partPdfs.Count);
        Assert.All(partPdfs, path => Assert.True(File.Exists(path)));
        int partPages = partPdfs.Sum(path => PageCountOf(File.ReadAllBytes(path)));
        Assert.Equal("", OutputValidator.CheckPdf(songPdf, partPages));
        Assert.Equal(["Part 1 of 3 · bars 1-8", "Part 2 of 3 · bars 9-16", "Part 3 of 3 · bars 17-24"], BookmarkTitlesOf(songPdf));
        var pages = BookmarkPagesOf(songPdf);
        Assert.Equal(3, pages.Distinct().Count());
        Assert.Equal(pages.Order().ToList(), pages);
    }

    [Fact]
    public async Task TwoSongsWithTheSameCutName_EachKeepItsOwnSongPdf()
    {
        string sameStart = new('a', FileNamer.MaxSongNameLength);
        File.Delete(Path.Combine(input, "song.gp"));
        var settings = SettingsFor(onePdfPerSong: true);
        settings.Output.IfFileExists = ExistingFileMode.Skip;
        settings.Run.ParallelFiles = false;
        WriteSongOfEightBars($"{sameStart} one {sameStart}.gp", fret: 1);
        await RunAllAsync(settings);
        // Without the reports of earlier runs only this run's own names can keep the two songs apart.
        Directory.Delete(Path.Combine(output, ReportWriter.ReportsFolderName), recursive: true);
        WriteSongOfEightBars($"{sameStart} two {sameStart}.gp", fret: 3);

        var second = await RunAllAsync(settings);
        var third = await RunAllAsync(settings);

        Assert.EndsWith(" - sheets (2).pdf", second[1].SongSheet);
        Assert.True(File.Exists(second[1].SongSheet), second[1].SongSheet);
        Assert.EndsWith(" - sheets.pdf (exists, skipped)", third[0].SongSheet);
        Assert.EndsWith(" - sheets (2).pdf (exists, skipped)", third[1].SongSheet);
        Assert.Equal(2, Directory.GetFiles(output, "* - sheets*.pdf", SearchOption.AllDirectories).Length);
    }

    private void WriteSongOfEightBars(string name, int fret) => File.WriteAllBytes(
        Path.Combine(input, name), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(Enumerable.Repeat(fret, 8).ToArray())));

    private static async Task<List<FileReport>> RunAllAsync(WizardSettings settings)
    {
        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        return [.. result.Files.OrderBy(file => file.RelativePath, StringComparer.OrdinalIgnoreCase)];
    }

    [Fact]
    public async Task OptionOn_EachPartStartsOnANewPage()
    {
        var song = await RunAsync(SettingsFor(onePdfPerSong: true));

        byte[] songPdf = File.ReadAllBytes(song.SongSheet);
        int pagesOfFirstPart = PageCountOf(File.ReadAllBytes(song.Parts[0].Outputs.Single(path => path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))));
        // One page per part here, so three bookmarks on three different pages and no page shared by two parts.
        Assert.Equal(3 * pagesOfFirstPart, PageCountOf(songPdf));
        Assert.Equal(3, BookmarkTitlesOf(songPdf).Count);
    }

    [Fact]
    public async Task ArabicTextInOnePart_IsNamedOnceInThatPart_AlsoWithSeveralSpeeds()
    {
        var song = TestSongs.FromBarFrets([.. Enumerable.Range(0, 24).Select(bar => bar % 6)]);
        song.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Text = "\u0645\u0642\u062F\u0645\u0629";
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(song));
        var settings = SettingsFor(onePdfPerSong: true);
        settings.Practice.Speeds = "70, 100";

        var report = await RunAsync(settings);

        Assert.Equal(FileStatus.Success, report.Status);
        Assert.Single(report.Parts[0].Warnings, warning => warning.Contains("Arabic", StringComparison.Ordinal));
        Assert.DoesNotContain(report.Parts.Skip(1).SelectMany(part => part.Warnings), warning => warning.Contains("Arabic", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SeveralPracticeSpeeds_GiveEachPartOnceInTheSongPdf()
    {
        var settings = SettingsFor(onePdfPerSong: true);
        settings.Practice.Speeds = "70, 100";

        var song = await RunAsync(settings);

        Assert.Equal(6, song.Parts.Sum(part => part.Outputs.Count(path => path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))));
        byte[] songPdf = File.ReadAllBytes(song.SongSheet);
        Assert.Equal(3, BookmarkTitlesOf(songPdf).Count);
        Assert.Equal(3, PageCountOf(songPdf));
    }

    [Fact]
    public async Task EveryNBeats_GivesOneSongPdfWithEveryPiece()
    {
        var settings = SettingsFor(onePdfPerSong: true);
        settings.Split.Method = SplitMethod.EveryNBeats;
        settings.Split.BeatsPerPart = 2;

        var song = await RunAsync(settings);

        byte[] songPdf = File.ReadAllBytes(song.SongSheet);
        Assert.Equal(song.Parts.Count(part => part.Status == FileStatus.Success), BookmarkTitlesOf(songPdf).Count);
        Assert.Equal("", OutputValidator.CheckPdf(songPdf, PageCountOf(songPdf)));
    }

    [Fact]
    public async Task RunAgainWithSkip_KeepsTheSongPdfAndNamesItAsSkipped()
    {
        var settings = SettingsFor(onePdfPerSong: true);
        await RunAsync(settings);

        var song = await RunAsync(settings);

        Assert.Equal(PartWriter.SkippedOutputText(Path.Combine(output, "song", SongPdfName)), song.SongSheet);
        Assert.Single(Directory.GetFiles(output, "* - sheets.pdf", SearchOption.AllDirectories));
        Assert.Empty(song.Warnings);
        Assert.All(song.Parts, part => Assert.Empty(part.Warnings));
    }

    [Fact]
    public void SongBook_AsksForASheetOnlyWhileTheLastPartStillNeedsOne()
    {
        var sheet = new SheetSettings();
        var drawing = SheetWriter.Draw(GuitarProWriter.ToBytes(TestSongs.FromAlphaTex(":8 0.6 0.6 3.6 r |")), sheet);
        var heading = new SheetHeading("Riff", "Part 1 of 1", "");
        var book = new SongSheetBook();
        Assert.False(book.Wants(PracticeSpeeds.FullSpeed));
        book.StartPart("Part 1 of 1");
        Assert.True(book.Wants(70));

        book.AddSheet(70, heading, drawing);

        Assert.False(book.Wants(85));
        Assert.True(book.Wants(PracticeSpeeds.FullSpeed));
        book.AddSheet(PracticeSpeeds.FullSpeed, heading, drawing);
        Assert.False(book.Wants(PracticeSpeeds.FullSpeed));
    }

    [Fact]
    public void SongBook_ForgottenPart_IsNotNamedAsMissing_AndOneMissingPartSaysItsSheet()
    {
        var book = new SongSheetBook();
        book.StartPart("Part 1 of 2");
        book.StartPart("Part 2 of 2");
        book.ForgetLastPart();

        Assert.Equal(["Part 1 of 2"], book.MissingParts);
        Assert.StartsWith("Not in this PDF (its sheet could not be made)", SongSheetBook.MissingNote(book.MissingParts), StringComparison.Ordinal);
        Assert.StartsWith("Not in this PDF (their sheets could not be made)", SongSheetBook.MissingNote(["a", "b"]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task EverySheetFailing_GivesNoSongPdfAndAWarning()
    {
        var settings = SettingsFor(onePdfPerSong: true);
        settings.Split.Method = SplitMethod.WholeSong;
        var planned = await new BatchProcessor().RunAsync(settings, true, null, CancellationToken.None);
        string partPdf = planned.Files.Single().Parts.Single().Outputs.Single(path => path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
        Directory.CreateDirectory(Path.GetDirectoryName(partPdf)!);
        using var locked = new FileStream(PartWriter.TemporaryPath(partPdf), FileMode.Create, FileAccess.ReadWrite, FileShare.None);

        var song = await RunAsync(settings);

        Assert.Equal("", song.SongSheet);
        Assert.Contains("The PDF for the whole song was not made: no part's sheet could be made.", song.Warnings);
        Assert.False(File.Exists(Path.Combine(output, "song", SongPdfName)));
    }

    [Fact]
    public async Task AcrossSongsKeepLast_RemovesThePartsAndTheSongPdfOfASongWithNoPartLeft()
    {
        const string Riff = ":8 0.6 0.6 3.6 0.6 5.6 0.6 3.6 0.6";
        string songs = Path.Combine(temp.Path, "across");
        Directory.CreateDirectory(songs);
        File.WriteAllBytes(Path.Combine(songs, "a.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex($"\\track \"Guitar\" {Riff} |")));
        File.WriteAllBytes(Path.Combine(songs, "b.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex($"\\track \"Guitar\" {Riff} | :1 r |")));
        var settings = BuiltInPresets.Create(BuiltInPresets.OneBarRiffsPresetName);
        settings.Input.InputFolder = songs;
        settings.Output.OutputFolder = output;
        settings.Sheets.MakeSheets = true;
        settings.Sheets.OnePdfPerSong = true;
        settings.Duplicates.Keep = KeepWhichCopies.Last;
        settings.Run.ParallelFiles = false;

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var songA = result.Files.Single(file => file.RelativePath == "a.gp");
        Assert.Equal(FileStatus.Skipped, songA.Status);
        Assert.Equal("", songA.SongSheet);
        Assert.DoesNotContain(Directory.GetFiles(output, "*.pdf", SearchOption.AllDirectories), path => Path.GetFileName(path).StartsWith("a ", StringComparison.Ordinal));
        Assert.NotEqual("", result.Files.Single(file => file.RelativePath == "b.gp").SongSheet);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ASongPdfWithAPageThatAnotherSongKeeps_SaysSo(bool sharesARiff, bool onePdfPerSong)
    {
        const string Riff = ":8 0.6 0.6 3.6 0.6 5.6 0.6 3.6 0.6";
        // Another rhythm and other steps, so no run of the app takes one for the other; b is by far the bigger file and goes first.
        const string Other = ":4 1.5 8.5 2.4 r | :16 9.4 7.4 5.4 4.4 2.4 9.5 7.5 5.5 :2 3.3 | :8 10.3 9.2 7.1 5.1 3.1 2.2 1.3 4.4";
        const string Third = ":2 2.4 7.4";
        string songs = Path.Combine(temp.Path, "shared");
        Directory.CreateDirectory(songs);
        File.WriteAllBytes(Path.Combine(songs, "a.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex($"\\track \"Guitar\" {(sharesARiff ? Riff : Third)} |")));
        File.WriteAllBytes(Path.Combine(songs, "b.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex($"\\track \"Guitar\" {Riff} | {Other} |")));
        var settings = BuiltInPresets.Create(BuiltInPresets.OneBarRiffsPresetName);
        settings.Input.InputFolder = songs;
        settings.Output.OutputFolder = output;
        settings.Sheets.MakeSheets = true;
        settings.Sheets.OnePdfPerSong = onePdfPerSong;
        settings.Run.ParallelFiles = false;

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var songB = result.Files.Single(file => file.RelativePath == "b.gp");
        var notes = songB.Warnings.Where(note => note.EndsWith(InformationNote.SavedWithAnotherPart, StringComparison.Ordinal)).ToList();
        if (!sharesARiff || !onePdfPerSong)
        {
            Assert.Equal([], notes);
            return;
        }

        Assert.True(notes.SequenceEqual(["1 part in the song PDF has no file of its own, because the same music is saved with another part."]),
            string.Join(" / ", result.Files.SelectMany(file => file.Parts.Select(part => $"{file.RelativePath} {part.Status} {part.Reason}")
                .Concat(file.Warnings).Append($"sheet {file.SongSheet} at {file.TimeTaken}"))));
        Assert.True(File.Exists(songB.SongSheet));
        Assert.Equal(DoneKind.Plain, songB.DoneKind);
    }

    [Fact]
    public async Task OptionTurnedOnAfterAnEarlierRun_StillMakesTheSongPdfFromTheSkippedParts()
    {
        await RunAsync(SettingsFor(onePdfPerSong: false));

        var result = await new BatchProcessor().RunAsync(SettingsFor(onePdfPerSong: true), false, null, CancellationToken.None);

        var song = result.Files.Single();
        Assert.Equal(Path.Combine(output, "song", SongPdfName), song.SongSheet);
        Assert.Equal(3, BookmarkTitlesOf(File.ReadAllBytes(song.SongSheet)).Count);
        Assert.Equal(FileStatus.Success, song.Status);
        Assert.All(song.Parts, part => Assert.Equal(FileStatus.Skipped, part.Status));
        Assert.DoesNotContain(result.Notices, notice => notice.Contains("already exist", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ASecondRunWithTheSongPdfThere_StaysSkipped()
    {
        await RunAsync(SettingsFor(onePdfPerSong: true));

        var song = await RunAsync(SettingsFor(onePdfPerSong: true));

        Assert.Equal(FileStatus.Skipped, song.Status);
    }

    [Fact]
    public async Task APreviewOfASongWhosePartsAreAllLeftOutAsTheSameMusic_StaysSkipped()
    {
        const string Riff = ":8 0.6 0.6 3.6 0.6 5.6 0.6 3.6 0.6";
        string songs = Path.Combine(temp.Path, "twins");
        Directory.CreateDirectory(songs);
        File.WriteAllBytes(Path.Combine(songs, "a.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex($"\\track \"Guitar\" {Riff} |")));
        File.WriteAllBytes(Path.Combine(songs, "b.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex($"\\track \"Guitar\" {Riff} | :1 r |")));
        var settings = BuiltInPresets.Create(BuiltInPresets.OneBarRiffsPresetName);
        settings.Input.InputFolder = songs;
        settings.Output.OutputFolder = output;
        settings.Sheets.MakeSheets = true;
        settings.Sheets.OnePdfPerSong = true;
        settings.Run.ParallelFiles = false;

        var result = await new BatchProcessor().RunAsync(settings, true, null, CancellationToken.None);

        var twin = result.Files.Single(file => file.RelativePath == "b.gp");
        Assert.All(twin.Parts, part => Assert.Equal(FileStatus.Skipped, part.Status));
        Assert.Equal(FileStatus.Skipped, twin.Status);
    }

    [Fact]
    public async Task OptionOff_WritesNoSongPdfAndTheFilesAreAsBefore()
    {
        var song = await RunAsync(SettingsFor(onePdfPerSong: false));

        Assert.Equal("", song.SongSheet);
        Assert.False(File.Exists(Path.Combine(output, "song", SongPdfName)));
        Assert.Equal(3, Directory.GetFiles(output, "*.pdf", SearchOption.AllDirectories).Length);
    }

    [Fact]
    public async Task PdfSheetsOff_WritesNoSongPdfEvenWhenTheOptionIsOn()
    {
        var song = await RunAsync(SettingsFor(onePdfPerSong: true, makeSheets: false));

        Assert.Equal("", song.SongSheet);
        Assert.Empty(Directory.GetFiles(output, "*.pdf", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task PartWhoseSheetFails_IsLeftOutOfTheSongPdfAndWarnedAbout()
    {
        var settings = SettingsFor(onePdfPerSong: true);
        var planned = await new BatchProcessor().RunAsync(settings, true, null, CancellationToken.None);
        string secondPartPdf = planned.Files.Single().Parts[1].Outputs.Single(path => path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
        Directory.CreateDirectory(Path.GetDirectoryName(secondPartPdf)!);
        // A sheet of an earlier run that is still open in a PDF viewer: this part's sheet cannot be written.
        using var locked = new FileStream(PartWriter.TemporaryPath(secondPartPdf), FileMode.Create, FileAccess.ReadWrite, FileShare.None);

        var song = await RunAsync(settings);

        Assert.Equal(1, song.SheetsMissing);
        Assert.Contains(song.Parts[1].Warnings, warning => warning.StartsWith("PDF sheet not made", StringComparison.Ordinal));
        byte[] songPdf = File.ReadAllBytes(song.SongSheet);
        Assert.Equal(["Part 1 of 3 · bars 1-8", "Part 3 of 3 · bars 17-24"], BookmarkTitlesOf(songPdf));
    }

    [Fact]
    public void SongBook_NamesTheMissingPartOnItsFirstPage()
    {
        var sheet = new SheetSettings();
        var book = new SongSheetBook();
        var part = GuitarProWriter.ToBytes(TestSongs.FromAlphaTex("\\title \"Riff\" . :8 0.6 0.6 3.6 0.6 5.6 0.6 3.6 r |"));
        book.StartPart("Part 1 of 3 · bars 1-8");
        book.AddSheet(PracticeSpeeds.FullSpeed, new SheetHeading("Riff", "Part 1 of 3 · bars 1-8", ""), SheetWriter.Draw(part, sheet));
        book.StartPart("Part 2 of 3 · bars 9-16");
        book.StartPart("Part 3 of 3 · bars 17-24");
        book.AddSheet(PracticeSpeeds.FullSpeed, new SheetHeading("Riff", "Part 3 of 3 · bars 17-24", ""), SheetWriter.Draw(part, sheet));

        var file = book.Make(sheet, "Riff");

        Assert.Equal(["Part 2 of 3 · bars 9-16"], book.MissingParts);
        Assert.Equal(["Part 1 of 3 · bars 1-8", "Part 3 of 3 · bars 17-24"], BookmarkTitlesOf(file.Bytes));
        var note = SheetPdfWriter.NoteLines(SongSheetBook.MissingNote(book.MissingParts), PaperSize.A4);
        Assert.Contains("Part 2 of 3", string.Join(" ", note), StringComparison.Ordinal);
        Assert.Equal("", OutputValidator.CheckPdf(file.Bytes, file.PageCount));
    }

    [Fact]
    public async Task OptionOn_TheSongPdfIsListedInTheReportAndOnTheSongRow()
    {
        var song = await RunAsync(SettingsFor(onePdfPerSong: true));

        string csv = ReportWriter.BuildCsv([song], output);
        Assert.Contains(Path.Combine("song", SongPdfName), csv, StringComparison.Ordinal);
        var songRow = ReportRows.Of(song).Single(row => row.Part == null);
        Assert.Equal(song, songRow.File);
        Assert.Equal(3, ReportRows.Of(song).Count(row => row.Part != null));
    }

    [Fact]
    public async Task OptionOn_ThePreviewNamesTheSongPdfAndWritesNothing()
    {
        var result = await new BatchProcessor().RunAsync(SettingsFor(onePdfPerSong: true), true, null, CancellationToken.None);

        Assert.Equal(Path.Combine(output, "song", SongPdfName), result.Files.Single().SongSheet);
        Assert.False(Directory.Exists(output));
    }

    [Fact]
    public async Task DemoLimit_StillCountsSongsNotPdfs()
    {
        File.WriteAllBytes(Path.Combine(input, "second.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(1, 2, 3, 4, 5, 6, 7, 8)));
        var settings = SettingsFor(onePdfPerSong: true);

        var result = await new BatchProcessor(demoSongs: new DemoSongCount(temp.Path, isDemo: true, places: 1)).RunAsync(settings, false, null, CancellationToken.None);

        Assert.Equal(1, result.Successful);
        Assert.Single(result.Files, file => file.Status == FileStatus.Success);
        Assert.Single(Directory.GetFiles(output, "* - sheets.pdf", SearchOption.AllDirectories));
    }

    [Fact]
    public void Setting_IsOffByDefault()
    {
        Assert.False(new SheetSettings().OnePdfPerSong);
    }

    [Fact]
    public void OldSettingsFile_LoadsTheOptionOff_AndASavedOnStaysOn()
    {
        using var folder = new TempFolder("songpdf-settings");
        File.WriteAllText(Path.Combine(folder.Path, "settings.json"), "{ \"Sheets\": { \"MakeSheets\": true } }");
        var old = new SettingsStore(folder.Path).LoadLast();
        File.WriteAllText(Path.Combine(folder.Path, "settings.json"), "{ \"Sheets\": { \"MakeSheets\": true, \"OnePdfPerSong\": true } }");
        var saved = new SettingsStore(folder.Path).LoadLast();

        Assert.True(old.Sheets.MakeSheets);
        Assert.False(old.Sheets.OnePdfPerSong);
        Assert.True(saved.Sheets.OnePdfPerSong);
    }

    [Fact]
    public async Task ReadOnlySongPdf_WithOverwrite_OnlyThePdfIsMissing()
    {
        var settings = SettingsFor(onePdfPerSong: true);
        settings.Output.IfFileExists = ExistingFileMode.Overwrite;
        var first = await RunAsync(settings);
        File.SetAttributes(first.SongSheet, FileAttributes.ReadOnly);

        var song = await RunAsync(settings);

        File.SetAttributes(first.SongSheet, FileAttributes.Normal);
        Assert.Equal(FileStatus.Success, song.Status);
        Assert.Equal("", song.SongSheet);
        Assert.Contains(song.Warnings, warning => warning.Contains("read-only or open in another program", StringComparison.Ordinal));
        Assert.All(song.Parts, part => Assert.All(part.Outputs, path => Assert.True(File.Exists(path), path)));
    }

    [Fact]
    public async Task ReadOnlyPartPdf_WithOverwrite_OnlyThePdfIsMissing()
    {
        var settings = SettingsFor(onePdfPerSong: false);
        settings.Output.IfFileExists = ExistingFileMode.Overwrite;
        var first = await RunAsync(settings);
        string pdf = first.Parts[0].Outputs.Single(path => path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
        File.SetAttributes(pdf, FileAttributes.ReadOnly);

        var song = await RunAsync(settings);

        File.SetAttributes(pdf, FileAttributes.Normal);
        Assert.Equal(FileStatus.Success, song.Status);
        Assert.Equal(FileStatus.Success, song.Parts[0].Status);
        Assert.Contains(song.Parts[0].Warnings, warning => warning.Contains("read-only or open in another program", StringComparison.Ordinal));
        Assert.DoesNotContain(pdf, song.Parts[0].Outputs);
        Assert.Contains(song.Parts[0].Outputs, path => path.EndsWith(".gp", StringComparison.OrdinalIgnoreCase));
        Assert.Empty(Directory.GetFiles(output, "*" + PartWriter.TemporarySuffix, SearchOption.AllDirectories));
    }
}
