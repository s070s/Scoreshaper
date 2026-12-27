using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Validation;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>The words of a Preview, of a catalogue run in the Demo, and the line about bars that hold too many notes.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class RunWordsAfterPreviewTests : IDisposable
{
    private const string Riff = ":8 0.6 0.6 3.6 0.6 5.6 0.6 3.6 0.6";

    private readonly TempFolder temp = new("previewwords");

    public void Dispose() => temp.Dispose();

    private WizardSettings TwoSongs(OutputFormat format)
    {
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = Path.Combine(temp.Path, "in");
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        settings.Output.Format = format;
        Directory.CreateDirectory(settings.Input.InputFolder);
        File.WriteAllBytes(Path.Combine(settings.Input.InputFolder, "a.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex($"\\track \"Guitar\" {Riff} |")));
        File.WriteAllBytes(Path.Combine(settings.Input.InputFolder, "b.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex($"\\title \"Other file\" . \\track \"Guitar\" {Riff} |")));
        return settings;
    }

    private static Task<BatchResult> Run(WizardSettings settings, bool previewOnly, int? songLimit = null) =>
        new BatchProcessor(songLimit: songLimit).RunAsync(settings, previewOnly, null, CancellationToken.None);

    [Fact]
    public void APreviewedSongWithANote_IsReadyCheck_AndAMadeOneIsDoneCheck()
    {
        var planned = new FileReport { Status = FileStatus.Success, IsPlan = true, Warnings = ["Bar 2: a tempo of 0 BPM was ignored."] };
        var made = new FileReport { Status = FileStatus.Success, Warnings = ["Bar 2: a tempo of 0 BPM was ignored."] };

        Assert.Equal("Ready, check", StatusWords.OfSong(planned));
        Assert.Equal("Done, check", StatusWords.OfSong(made));
    }

    [Fact]
    public async Task ACataloguePreview_IsReady_AndSaysWillBe()
    {
        var song = (await Run(TwoSongs(OutputFormat.CatalogOnly), previewOnly: true)).Files[0];

        Assert.Equal("Ready", StatusWords.OfSong(song));
        Assert.Equal(SongProcessor.PlannedCatalogReason, song.Reason);
    }

    [Theory]
    [InlineData(true, "Same music as a.gp, will be saved as ")]
    [InlineData(false, "Same music as a.gp, saved as ")]
    public async Task SameMusic_NamesAPlannedFileAsPlanned(bool previewOnly, string start)
    {
        var settings = TwoSongs(OutputFormat.GuitarPro);
        settings.Library.SkipSameMusic = true;

        var files = (await Run(settings, previewOnly)).Files;

        Assert.StartsWith(start, files[1].Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheDemoWithACatalogueOnly_SpeaksOfTheCatalogue()
    {
        var made = await Run(TwoSongs(OutputFormat.CatalogOnly), previewOnly: false, songLimit: 1);
        var planned = await Run(TwoSongs(OutputFormat.CatalogOnly), previewOnly: true, songLimit: 1);

        string notice = Assert.Single(made.Notices, line => line.StartsWith("Demo version", StringComparison.Ordinal));
        Assert.Contains("1 song in the catalogue", notice, StringComparison.Ordinal);
        Assert.Contains("move these songs out of the songs folder", notice, StringComparison.Ordinal);
        Assert.DoesNotContain("songs saved", notice, StringComparison.Ordinal);
        Assert.Contains(planned.Notices, line => line.Contains("Process puts 1 songs per run into the catalogue", StringComparison.Ordinal));
    }

    [Fact]
    public void TheCountAndTheFolderSentences()
    {
        Assert.Equal("Demo: 6 of 10 songs in the catalogue", RunInfoTexts.DemoCountLine(6, 10, isCatalogOnly: true));
        var output = new OutputSettings { FolderPerInstrument = false, FolderPerSong = false, FolderPerTrack = false };

        string sentence = ResultSentences.Output(output, new SheetSettings(), new TrackSettings());

        Assert.Contains("in the same subfolders as in the songs folder", sentence, StringComparison.Ordinal);
        Assert.DoesNotContain("input", sentence, StringComparison.Ordinal);
    }

    private static List<string> LongBars(string alphaTex) => OutputValidator.LongBarWarnings(TestSongs.FromAlphaTex(alphaTex));

    [Fact]
    public void ABarWithTooManyNotes_IsNamedWithItsTracks()
    {
        var warnings = LongBars("\\track \"Lead\" \\ts 2 4 :4 0.6 0.6 0.6 0.6 | \\track \"Bass\" :4 0.6 0.6 0.6 0.6 |");

        string line = Assert.Single(warnings);
        Assert.StartsWith("Bar 1 holds more notes than its time signature allows (Lead, Bass), so its end", line, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\\track \"Lead\" \\ts 2 4 :4 0.6 0.6 r r |")]
    [InlineData("\\track \"Lead\" :4 0.6 |")]
    public void SurplusRestsAndShortBars_GiveNoLine(string alphaTex) => Assert.Empty(LongBars(alphaTex));

    [Fact]
    public void SevenLongBars_NameFiveAndTwoMore()
    {
        string bars = string.Join(" ", Enumerable.Repeat("0.6 0.6 0.6 0.6 |", 7));

        string line = Assert.Single(LongBars("\\track \"Lead\" \\ts 2 4 :4 " + bars));

        Assert.StartsWith("Bars 1, 2, 3, 4, 5 and 2 more hold more notes", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARun_NamesTheLongBar()
    {
        var settings = TwoSongs(OutputFormat.GuitarPro);
        File.WriteAllBytes(Path.Combine(settings.Input.InputFolder, "a.gp"),
            TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex("\\track \"Lead\" \\ts 2 4 :4 0.6 0.6 0.6 0.6 |")));

        var song = (await Run(settings, previewOnly: true)).Files[0];

        Assert.Contains(song.Warnings, line => line.StartsWith("Bar 1 holds more notes", StringComparison.Ordinal));
    }

    private static FileReport Planned(string name, FileStatus status, string reason = "")
    {
        var song = new FileReport { RelativePath = name, Status = status, Reason = reason };
        return song;
    }

    [Fact]
    public void ADryRun_NamesTheSkippedSongs_AndTheNumberOfFiles()
    {
        var planned = Planned("a.gp", FileStatus.Success);
        planned.Parts.Add(new PartReport { Status = FileStatus.Pending, Outputs = [Path.Combine(temp.Path, "a 1.gp")] });
        planned.Parts.Add(new PartReport { Status = FileStatus.Pending, Outputs = [Path.Combine(temp.Path, "a 2.gp")] });
        var skipped = Planned("b.gp", FileStatus.Skipped, "Exact copy of a.gp");
        var waiting = Planned("c.gp", FileStatus.Skipped, "Key unclear");
        waiting.NeedsKeyChoice = true;

        var lines = RunSizeNotices.DryRunLines(new BatchResult { Files = [planned, skipped, waiting] });

        Assert.Equal(["  Skipped: b.gp — Exact copy of a.gp", "Process will write 2 files (1 song, 2 parts)."], lines);
        Assert.Equal("No song files would be written.", RunSizeNotices.DryRunLines(new BatchResult { Files = [skipped] })[^1]);
    }
}
