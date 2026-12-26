using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Tracks;

/// <summary>
/// The family a track has in the whole song stays with it after the split. "Melody" has a saxophone sound and is a singer only by
/// its words: they are under 10 of its 16 notes, but under only 2 of the 8 notes of the second part.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public sealed class SongFamilyTests : IDisposable
{
    private const string Song =
        "\\title \"T\" . \\track \"Guitar\" :4 0.6 2.6 3.6 5.6 | 7.6 8.6 10.6 12.6 | 1.5 2.5 3.5 4.5 | 5.5 6.5 7.5 8.5 | " +
        "\\track \"Melody\" \\instrument 65 \\tuning E4 B3 G3 D3 A2 E2 \\lyrics \"la la la la la la la la la la\" :4 5.1 7.1 8.1 5.1 | 7.1 8.1 10.1 7.1 | 3.1 5.1 7.1 3.1 | 10.1 12.1 8.1 10.1 |";

    private readonly TempFolder temp = new("song-families");

    public void Dispose() => temp.Dispose();

    private WizardSettings Settings(bool keepLyrics)
    {
        var settings = new WizardSettings();
        settings.Input.InputFolder = Path.Combine(temp.Path, "in");
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        settings.Split.BarsPerPart = 2;
        settings.Split.MinimumBarsPerPart = 1;
        settings.Keep.Lyrics = keepLyrics;
        Directory.CreateDirectory(settings.Input.InputFolder);
        File.WriteAllBytes(SongPath(settings), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(Song)));
        return settings;
    }

    private static string SongPath(WizardSettings settings) => Path.Combine(settings.Input.InputFolder, "song.gp");

    private static void AfterSplit(WizardSettings settings, TrackOperationKind kind, string rule, string replace = "", string with = "") =>
        settings.Tracks.Operations.Add(new TrackOperationSettings
        {
            Kind = kind,
            Rule = rule,
            ReplaceText = replace,
            WithText = with,
            NewName = with,
            FamilyOrder = "Vocals, Guitars",
            When = OperationTiming.AfterSplit,
        });

    /// <summary>The track names of each of the song's two parts.</summary>
    private static async Task<List<string>> PartTracks(WizardSettings settings)
    {
        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        return [.. result.Files.Single().Parts.Select(part => part.Tracks)];
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RemoveVocals_AfterSplit_TakesTheSingerFromEveryPart(bool keepLyrics)
    {
        var settings = Settings(keepLyrics);
        AfterSplit(settings, TrackOperationKind.Remove, "Vocals");

        Assert.Equal(["Guitar", "Guitar"], await PartTracks(settings));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task KeepOnlyVocals_AfterSplit_KeepsTheSingerInEveryPart(bool keepLyrics)
    {
        var settings = Settings(keepLyrics);
        AfterSplit(settings, TrackOperationKind.KeepOnly, "Vocals");

        Assert.Equal(["Melody", "Melody"], await PartTracks(settings));
    }

    [Fact]
    public async Task Reorder_AfterSplit_PutsTheSingerFirstInEveryPart()
    {
        var settings = Settings(keepLyrics: true);
        AfterSplit(settings, TrackOperationKind.Reorder, "All");

        Assert.Equal(["Melody, Guitar", "Melody, Guitar"], await PartTracks(settings));
    }

    [Fact]
    public async Task ARenamedTrack_IsMatchedByItsNewName()
    {
        var settings = Settings(keepLyrics: true);
        AfterSplit(settings, TrackOperationKind.Rename, "\"Guitar\"", replace: "Guitar", with: "Vocals 2");
        AfterSplit(settings, TrackOperationKind.KeepOnly, "Vocals");

        Assert.Equal(["Vocals 2, Melody", "Vocals 2, Melody"], await PartTracks(settings));
    }

    [Fact]
    public async Task AMergedTrack_IsMatchedByItsNewName()
    {
        var settings = Settings(keepLyrics: true);
        AfterSplit(settings, TrackOperationKind.Duplicate, "\"Guitar\"");
        AfterSplit(settings, TrackOperationKind.Merge, "\"Guitar\"", with: "Backing Vocals");
        AfterSplit(settings, TrackOperationKind.KeepOnly, "Vocals");

        Assert.Equal(["Backing Vocals, Melody", "Backing Vocals, Melody"], await PartTracks(settings));
    }

    [Fact]
    public async Task ACopyOfTheSinger_KeepsItsFamily()
    {
        var settings = Settings(keepLyrics: true);
        AfterSplit(settings, TrackOperationKind.Duplicate, "\"Melody\"");
        AfterSplit(settings, TrackOperationKind.Remove, "Vocals");

        Assert.Equal(["Guitar", "Guitar"], await PartTracks(settings));
    }

    [Fact]
    public void AWholeSong_WithLyricsOff_StillKnowsItsSinger()
    {
        var settings = Settings(keepLyrics: false);
        AfterSplit(settings, TrackOperationKind.KeepOnly, "Vocals");

        bool isMade = new SongProcessor(settings, false, new HashSet<string>()).TryMakeWholeSongMidi(SongPath(settings), "song.gp", out _, out string problem);

        Assert.True(isMade, problem);
    }
}
