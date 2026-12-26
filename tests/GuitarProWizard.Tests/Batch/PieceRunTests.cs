using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>Whole runs with "Every N beats": what is compared, and how the left-out pieces are named.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class PieceRunTests : IDisposable
{
    private const string TwoEqualBars = "\\track \"Guitar\" :4 0.6 1.6 2.6 3.6 | 0.6 1.6 2.6 3.6 |";
    private const string OneNoteGuitar = "\\track \"Guitar\" :4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 |";
    private const string ChangingBass =
        "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 0.4 1.4 1.4 | 2.4 2.4 3.4 3.4 | 4.4 4.4 5.4 5.4 | 6.4 6.4 7.4 7.4 |";
    private const string RisingGuitar = "\\track \"Guitar\" :4 0.6 1.6 2.6 3.6 | 5.6 6.6 7.6 8.6 |";
    private const string SameDrumBars = "\\track \"Drums\" \\instrument percussion :4 36 38 42 36 | 36 38 42 36 |";

    private readonly TempFolder temp = new("piece-runs");

    public void Dispose() => temp.Dispose();

    private async Task<FileReport> Preview(string tracks, string preset, Action<WizardSettings> change)
    {
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        var score = TestSongs.FromAlphaTex("\\title \"T\" . " + tracks);
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(score));
        var settings = BuiltInPresets.Create(preset);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        change(settings);
        var result = await new BatchProcessor().RunAsync(settings, true, null, CancellationToken.None);
        return result.Files.Single();
    }

    [Fact]
    public async Task Notes_CountPiecesAndNameTheWholeBarOnce()
    {
        var file = await Preview(TwoEqualBars, "Practice parts of 2 beats", settings => settings.Duplicates.Mode = DuplicateRemovalMode.InWholeSong);

        Assert.Equal(["2 pieces left out: 1 repeat of bar 1"], file.Parts.Select(part => part.LeftOutSummary).Where(note => note.Length > 0));
    }

    [Theory]
    [InlineData(true, 8)]
    [InlineData(false, 1)]
    public async Task LookForRepeatsInAllTracks_ComparesTheTracksThatAreNotSaved(bool isAllTracks, int writtenParts)
    {
        var file = await Preview(OneNoteGuitar + " " + ChangingBass, "Practice parts of 2 beats, repeats left out", settings =>
        {
            settings.Tracks.KeepTracks = "Guitars";
            settings.Tracks.AnalysisMode = isAllTracks ? AnalysisTracksMode.AllTracks : AnalysisTracksMode.OutputTracks;
        });

        Assert.Equal(writtenParts, file.Parts.Count(part => part.SameAs.Length == 0));
    }

    [Fact]
    public async Task LookForRepeatsInTheDrums_LeavesOutTheSecondBarOfTheSameDrumming()
    {
        var file = await Preview(RisingGuitar + " " + SameDrumBars, "Practice parts of 2 beats, repeats left out", settings =>
        {
            settings.Tracks.KeepTracks = "Guitars";
            settings.Tracks.AnalysisMode = AnalysisTracksMode.TrackRule;
            settings.Tracks.AnalysisRule = "Drums";
        });

        Assert.Equal(2, file.Parts.Count(part => part.SameAs.Length == 0));
    }
}
