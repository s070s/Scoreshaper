using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Splitting;

/// <summary>A track that loses all its bars as repeats of the searched tracks says so; a silent track keeps its own reason.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class RepeatsLeftNothingTests : IDisposable
{
    private const string Reason = "All bars with notes were left out as repeats, because repeats are looked for in other tracks (Tracks > Look for repeats in).";
    private const string Silent = "This track has no notes in this song.";

    private const string DrumRiff = "36 38 42 38 | 36 36 38 38 | 42 42 36 36 | 38 42 38 42";
    private const string Drums = "\\track \"Drums\" \\instrument percussion :4 " + DrumRiff + " | " + DrumRiff + " |";
    private const string LateLead = "\\track \"Lead\" r.1 | r.1 | r.1 | r.1 | :4 1.1 2.1 3.1 4.1 | 5.1 6.1 7.1 8.1 | 9.1 8.1 7.1 6.1 | 5.1 4.1 3.1 2.1 |";
    private const string SilentLead = "\\track \"Lead\" r.1 | r.1 | r.1 | r.1 | r.1 | r.1 | r.1 | r.1 |";

    private readonly TempFolder temp = new("repeatsleft");

    public void Dispose() => temp.Dispose();

    private async Task<FileReport> Preview(string lead, string keepTracks = "", bool leaveOutSilentParts = false)
    {
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(TrackSongs.Build(Drums, lead)));
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        settings.Duplicates.Mode = DuplicateRemovalMode.InWholeSong;
        settings.Split.LeaveOutEmptyBars = true;
        settings.Split.LeaveOutSilentParts = leaveOutSilentParts;
        settings.Tracks.AnalysisMode = AnalysisTracksMode.TrackRule;
        settings.Tracks.AnalysisRule = "Drums";
        settings.Tracks.OutputFiles = OutputFilesMode.OnePerTrack;
        settings.Tracks.KeepTracks = keepTracks;
        var result = await new BatchProcessor().RunAsync(settings, true, null, CancellationToken.None);
        return result.Files.Single();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALeadOverARepeatedDrumPattern_HasNoFileAndSaysWhy(bool leaveOutSilentParts)
    {
        var file = await Preview(LateLead, leaveOutSilentParts: leaveOutSilentParts);

        Assert.Single(file.Parts);
        Assert.Contains(file.Warnings, warning => warning.EndsWith(Reason, StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheLeadAsTheOnlyKeptTrack_IsSkippedWithTheSameReason()
    {
        var file = await Preview(LateLead, keepTracks: "\"Lead\"");

        Assert.Equal(FileStatus.Skipped, file.Status);
        Assert.Equal(Reason, file.Reason);
    }

    [Fact]
    public async Task ATrackWithoutNotes_KeepsItsOwnReason()
    {
        var file = await Preview(SilentLead);

        Assert.Contains(file.Warnings, warning => warning.EndsWith(Silent, StringComparison.Ordinal));
        Assert.DoesNotContain(file.Warnings, warning => warning.EndsWith(Reason, StringComparison.Ordinal));
    }
}
