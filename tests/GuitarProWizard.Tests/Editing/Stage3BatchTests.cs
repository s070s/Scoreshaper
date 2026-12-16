using System.Text;
using System.Text.RegularExpressions;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;
using GuitarProWizard.Tests.Tracks;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// SS-ED3-BATCH-TESTS (E3-0490 to E3-0492): the large stage 3 song (<see cref="Stage3AllRowsTests.BuildSong"/>) goes through the batch tools: split, transpose, retune,
/// the catalog and the printable sheets. Nothing crashes, the four voices survive, a transpose keeps the clefs, the octave line and the ornaments, and the batch PDF
/// follows the paper choice (the page margins are fixed). Page choices other than the paper stay batch settings.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public sealed class Stage3BatchTests : IDisposable
{
    private const int LeadTrack = 0;
    private const int OctaveBar = 5;
    private const int ChordBar = 1;
    private const int Semitones = 2;
    private const float PointsPerMillimetre = 72f / 25.4f;
    private const float PageMarginMillimetres = 12;

    private readonly TempFolder temp = new("stage3-batch");
    private readonly string input;
    private readonly string output;

    public Stage3BatchTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
        File.WriteAllBytes(Path.Combine(input, "all rows.gp"), TestSongs.ToGuitarProBytes(Stage3AllRowsTests.BuildSong()));
    }

    public void Dispose() => temp.Dispose();

    private WizardSettings Settings(string preset)
    {
        var settings = BuiltInPresets.Create(preset);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Output.Format = OutputFormat.GuitarPro;
        return settings;
    }

    private static async Task<FileReport> Run(WizardSettings settings)
    {
        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None, null);
        return result.Files.Single();
    }

    private static List<string> GuitarProOutputs(FileReport file) =>
        [.. file.Parts.SelectMany(part => part.Outputs).Where(path => path.EndsWith(".gp", StringComparison.OrdinalIgnoreCase))];

    private static IEnumerable<Beat> LeadBeats(Score score) => score.Tracks[LeadTrack].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);

    private static string Clefs(Score score) => string.Join(",", score.Tracks[LeadTrack].Staves[0].Bars.Select(bar => $"{bar.Clef}/{bar.ClefOttava}"));

    private static string Octaves(Score score) => string.Join(",", LeadBeats(score).Select(beat => beat.Ottava));

    /// <summary>The hover tip of every beat of the lead track: dynamic, hairpin, slur, fermata, octave line, stem, beam and slash.</summary>
    private static string Ornaments(Score score) => string.Join(",", LeadBeats(score).Select(beat => Stage3Marks.TipFor(beat)));

    /// <summary>The number of notes in each voice of bar 2, where all four voices play.</summary>
    private static string VoiceNotes(Score score) => string.Join(",", score.Tracks[LeadTrack].Staves[0].Bars[ChordBar].Voices.Select(voice => voice.Beats.Sum(beat => beat.Notes.Count)));

    private async Task<Score> Transposed()
    {
        var settings = Settings("Whole song → Guitar Pro");
        settings.Pitch.Mode = TransposeMode.BySemitones;
        settings.Pitch.Semitones = Semitones;
        var file = await Run(settings);
        Assert.Equal(FileStatus.Success, file.Status);
        return ScoreReader.LoadFile(GuitarProOutputs(file).Single());
    }

    private static Score Built() => ScoreReader.Load(TestSongs.ToGuitarProBytes(Stage3AllRowsTests.BuildSong()));

    [Fact]
    public async Task Split_EveryFourBars_KeepsEveryBarAndAllFourVoices()
    {
        var file = await Run(Settings("Every 4 bars"));

        Assert.Equal(FileStatus.Success, file.Status);
        var parts = GuitarProOutputs(file).Select(path => ScoreReader.LoadFile(path)).ToList();
        Assert.True(parts.Count > 1);
        Assert.Equal(Built().MasterBars.Count, parts.Sum(part => part.MasterBars.Count));
        Assert.Equal("4,2,1", string.Join(",", parts.SelectMany(part => part.Tracks[LeadTrack].Staves[0].Bars).SelectMany(bar => bar.Voices.Skip(1)).Select(voice => voice.Beats.Sum(beat => beat.Notes.Count)).Where(count => count > 0)));
        Assert.Equal("1,4,1", VoiceNotesOfFirstBars(parts[0]));
    }

    private static string VoiceNotesOfFirstBars(Score part) => string.Join(",", part.Tracks[LeadTrack].Staves[0].Bars.Take(3).Select(bar => bar.Voices.Count(voice => voice.Beats.Any(beat => beat.Notes.Count > 0))));

    [Fact]
    public async Task Transpose_KeepsFourVoices_AndMovesEveryNoteUp()
    {
        var before = Built();
        var after = await Transposed();

        Assert.Equal(VoiceNotes(before), VoiceNotes(after));
        var pitchesBefore = LeadBeats(before).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue).ToList();
        Assert.Equal(pitchesBefore.Select(pitch => pitch + Semitones), LeadBeats(after).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue));
    }

    [Fact]
    public async Task Transpose_KeepsTheClefsAndTheClefChanges() => Assert.Equal(Clefs(Built()), Clefs(await Transposed()));

    [Fact]
    public async Task Transpose_KeepsTheOctaveLine()
    {
        var before = Built();
        var after = await Transposed();

        Assert.Contains(Ottavia._8va.ToString(), Octaves(before));
        Assert.Equal(Octaves(before), Octaves(after));
        Assert.Equal(Ottavia._8va, after.Tracks[LeadTrack].Staves[0].Bars[OctaveBar].Voices[0].Beats[0].Ottava);
    }

    [Fact]
    public async Task Transpose_KeepsTheOrnaments_DynamicsHairpinSlurFermataStemBeamAndSlash()
    {
        var before = Built();
        var after = await Transposed();

        string kept = Ornaments(before);
        foreach (string word in new[] { "Dynamic", "Hairpin", "Slur", "Fermata", "Stem", "Beam", "Slash" })
        {
            Assert.Contains(word, kept, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(kept, Ornaments(after));
    }

    [Fact]
    public async Task Retune_DropD_KeepsEveryPitchTheVoicesTheClefsAndTheOrnaments()
    {
        var before = Built();
        var settings = Settings("Whole song → Guitar Pro");
        settings.Pitch.Retune = RetuneTarget.DropD;
        settings.Pitch.RetuneTracks = "#1";

        var file = await Run(settings);

        Assert.Equal(FileStatus.Success, file.Status);
        var after = ScoreReader.LoadFile(GuitarProOutputs(file).Single());
        Assert.Equal("Drop D", SongFacts.TuningName(after.Tracks[LeadTrack]));
        Assert.Equal(LeadBeats(before).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue), LeadBeats(after).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue));
        Assert.Equal(VoiceNotes(before), VoiceNotes(after));
        Assert.Equal(Clefs(before), Clefs(after));
        Assert.Equal(Ornaments(before), Ornaments(after));
    }

    [Fact]
    public async Task Catalog_ListsTheSong_AndWritesNoSongFile()
    {
        var settings = Settings("Whole song → Guitar Pro");
        settings.Output.Format = OutputFormat.CatalogOnly;

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None, null);

        Assert.Equal(FileStatus.Success, result.Files.Single().Status);
        string[] lines = File.ReadAllLines(Path.Combine(result.ReportFolder, CatalogWriter.CsvFileName));
        Assert.Contains(lines, line => line.StartsWith("\"all rows.gp\"", StringComparison.Ordinal));
        Assert.Empty(Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData(PaperSize.A4, 595, 842)]
    [InlineData(PaperSize.Letter, 612, 792)]
    public async Task PrintableSheets_FollowThePaperChoice_AndKeepTheMarginsClear(PaperSize paper, int width, int height)
    {
        var settings = Settings("Printable practice sheets");
        settings.Sheets.Paper = paper;

        var file = await Run(settings);

        Assert.Equal(FileStatus.Success, file.Status);
        var pdfs = file.Parts.SelectMany(part => part.Outputs).Where(path => path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)).ToList();
        Assert.NotEmpty(pdfs);
        foreach (string pdf in pdfs)
        {
            var box = Regex.Match(Encoding.Latin1.GetString(File.ReadAllBytes(pdf)), @"/MediaBox\s*\[\s*0\s+0\s+([\d.]+)\s+([\d.]+)\s*\]");
            Assert.True(box.Success, pdf);
            Assert.Equal(width, Math.Round(double.Parse(box.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)));
            Assert.Equal(height, Math.Round(double.Parse(box.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture)));
        }

        // The picture of the first page of the stage 3 song has nothing in the side margins.
        var sheet = new SheetSettings { Paper = paper };
        var drawing = SheetWriter.Draw(TestSongs.ToGuitarProBytes(Stage3AllRowsTests.BuildSong()), sheet);
        byte[] png = SheetPdfWriter.PreviewPage(drawing, new SheetHeading("All rows", "", ""), paper, SheetWriter.DrawingScale(sheet), 0, 72);
        using var bitmap = SKBitmap.Decode(png);
        int marginPixels = (int)(PageMarginMillimetres * PointsPerMillimetre) - 1;
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < marginPixels; x++)
            {
                Assert.Equal(SKColors.White, bitmap.GetPixel(x, y));
                Assert.Equal(SKColors.White, bitmap.GetPixel(bitmap.Width - 1 - x, y));
            }
        }
    }
}
