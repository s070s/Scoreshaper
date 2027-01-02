using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>A note that cannot be played after a pitch change stops a song only when its track is saved.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class UnsavedTrackPitchTests : IDisposable
{
    // The fret-24 note of the lead is out of reach in D standard; the rhythm guitar fits.
    private const string Band = "\\title \"Band\" . " +
        "\\track \"Lead\" \\instrument 30 :4 24.1 22.1 20.1 r | r.1 | " +
        "\\track \"Rhythm\" \\instrument 29 :4 3.5 5.5 3.4 5.4 | 3.5.1 | " +
        "\\track \"Bass\" \\instrument 34 \\tuning G2 D2 A1 E1 :4 3.3 5.3 3.2 5.2 | 3.3.1 |";

    private readonly TempFolder temp = new("unsaved");
    private readonly string input;
    private readonly string output;

    public UnsavedTrackPitchTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
    }

    public void Dispose() => temp.Dispose();

    private async Task<FileReport> Run(string alphaTex, Action<WizardSettings> change)
    {
        File.WriteAllBytes(Path.Combine(input, "band.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(alphaTex)));
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        change(settings);
        var result = await new BatchProcessor().RunAsync(settings, previewOnly: false, null, CancellationToken.None);
        return result.Files.Single();
    }

    private static Action<WizardSettings> ToDStandard(string keepTracks, params TrackOperationSettings[] operations) => settings =>
    {
        settings.Pitch.Retune = RetuneTarget.DStandard;
        settings.Tracks.KeepTracks = keepTracks;
        settings.Tracks.Operations.AddRange(operations);
    };

    private static TrackOperationSettings Operation(TrackOperationKind kind, string rule, OperationTiming when = OperationTiming.BeforeSplit) =>
        new() { Kind = kind, Rule = rule, When = when };

    private static void AssertOnlyTheOthersAreRetuned(FileReport file)
    {
        Assert.Equal("", file.Reason);
        Assert.Equal(FileStatus.Success, file.Status);
        var written = ScoreReader.LoadFile(file.Parts.Single().Outputs.Single());
        Assert.Equal(["Rhythm", "Bass"], written.Tracks.Select(track => track.Name));
        Assert.Equal("D standard", Core.Library.SongFacts.TuningName(written.Tracks[0]));
        Assert.Equal([48, 50, 53, 55, 48], TrackSongs.Notes(written.Tracks[0]).Select(note => (int)note.RealValue));
        Assert.Contains(file.Changes, change => change.StartsWith("Rhythm: ", StringComparison.Ordinal));
        Assert.DoesNotContain(file.Changes.Concat(file.Warnings), line => line.Contains("Lead", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ARemovedTrack_ThatDoesNotFit_DoesNotStopTheSong() =>
        AssertOnlyTheOthersAreRetuned(await Run(Band, ToDStandard("", Operation(TrackOperationKind.Remove, "\"Lead\""))));

    [Fact]
    public async Task ATrackThatIsNotKept_AndDoesNotFit_DoesNotStopTheSong() =>
        AssertOnlyTheOthersAreRetuned(await Run(Band, ToDStandard("\"Rhythm\", \"Bass\"")));

    [Fact]
    public async Task ATrackLostToKeepOnly_ThatDoesNotFit_DoesNotStopTheSong() =>
        AssertOnlyTheOthersAreRetuned(await Run(Band, ToDStandard("", Operation(TrackOperationKind.KeepOnly, "\"Rhythm\", \"Bass\""))));

    [Fact]
    public async Task ASavedTrack_ThatDoesNotFit_StillStopsTheSong()
    {
        var file = await Run(Band, ToDStandard(""));

        Assert.Equal(FileStatus.Failed, file.Status);
        Assert.Contains("\"Lead\"", file.Reason);
        Assert.False(Directory.Exists(output) && Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories).Length > 0);
    }

    [Fact]
    public async Task DrumsOnly_WithATranspose_WritesTheDrums()
    {
        const string LowBand = "\\title \"Low\" . \\track \"Guitar\" \\instrument 29 :4 0.6 r r r | " +
            "\\track \"Drums\" \\instrument percussion :4 36 38 36 38 |";

        var file = await Run(LowBand, settings =>
        {
            settings.Pitch.Mode = TransposeMode.BySemitones;
            settings.Pitch.Semitones = -1;
            settings.Tracks.KeepTracks = "Drums";
        });

        Assert.Equal("", file.Reason);
        Assert.Equal(FileStatus.Success, file.Status);
        var written = ScoreReader.LoadFile(file.Parts.Single().Outputs.Single());
        Assert.Equal(4, TrackSongs.Notes(Assert.Single(written.Tracks)).Count());
    }

    [Fact]
    public async Task NearestKey_TakesTheShorterWay_WhenOnlyARemovedTrackDoesNotFit()
    {
        // The open low E of the lead cannot go down 4 semitones from E major to C major; the other guitar can.
        const string InE = "\\title \"E\" . \\track \"Lead\" \\instrument 30 :4 0.6 r r r | r.1 | " +
            "\\track \"Rhythm\" \\instrument 29 :4 7.5 9.5 6.4 7.4 | 9.4 6.3 8.3 9.3 |";

        var file = await Run(InE, settings =>
        {
            settings.Pitch.Mode = TransposeMode.ToKey;
            settings.Pitch.TargetKey = "C/Am";
            settings.Tracks.Operations.Add(Operation(TrackOperationKind.Remove, "\"Lead\""));
        });

        Assert.Equal(FileStatus.Success, file.Status);
        Assert.Equal(["Moved down 4 semitones"], file.Changes);
        Assert.DoesNotContain(file.Warnings, warning => warning.Contains("moved the other way", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AMergeThatTakesInTheTrack_StillStopsTheSong()
    {
        var file = await Run(Band, ToDStandard("\"Rhythm\"", Operation(TrackOperationKind.Merge, "\"Lead\", \"Rhythm\"")));

        Assert.Equal(FileStatus.Failed, file.Status);
        Assert.Contains("\"Lead\"", file.Reason);
    }

    [Fact]
    public async Task ARemoveAfterARename_StillCountsEveryTrack()
    {
        var rename = Operation(TrackOperationKind.Rename, "\"Lead\"");
        rename.ReplaceText = "Lead";
        rename.WithText = "Solo";

        var file = await Run(Band, ToDStandard("", rename, Operation(TrackOperationKind.Remove, "\"Solo\"")));

        Assert.Equal(FileStatus.Failed, file.Status);
    }

    [Fact]
    public async Task ATrackNumberAfterARemove_StillCountsEveryTrack()
    {
        // Tracks get new numbers when one is taken out, so a number in a later rule is not followed.
        var file = await Run(Band, ToDStandard("", Operation(TrackOperationKind.Remove, "Bass"), Operation(TrackOperationKind.Remove, "#1")));

        Assert.Equal(FileStatus.Failed, file.Status);
    }

    [Fact]
    public async Task ARemoveAfterTheSplit_StillStopsTheSong()
    {
        var file = await Run(Band, ToDStandard("", Operation(TrackOperationKind.Remove, "\"Lead\"", OperationTiming.AfterSplit)));

        Assert.Equal(FileStatus.Failed, file.Status);
    }
}
