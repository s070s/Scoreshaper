using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A file of the songs' extras that was edited by hand can have empty entries: they are left out and the rest is read.</summary>
[Collection(AlphaTabCollection.Name)]
public class SongExtrasFileTests
{
    private const string Song = "\\title \"T\" . \\track \"Lead\" :4 3.6 5.6 7.6 8.6 |";

    private static string SongPath(TempFolder folder, string name) => Path.Combine(folder.Path, name);

    private static string KeyInJson(TempFolder folder, string name) =>
        Path.GetFullPath(SongPath(folder, name)).ToUpperInvariant().Replace("\\", "\\\\", StringComparison.Ordinal);

    // The good song's entry stands beside a song that is null, one with a null entry and one without its lists.
    private static void WriteFile(TempFolder folder, string fileName, string goodEntry, string views = "")
    {
        string songs = $"\"{KeyInJson(folder, "good.gp")}\":{goodEntry},\"{KeyInJson(folder, "null.gp")}\":null,\"{KeyInJson(folder, "empty.gp")}\":[null]";
        File.WriteAllText(Path.Combine(folder.Path, fileName), "{\"version\":1,\"songs\":{" + songs + "}" + views + "}");
    }

    private static void LoadEach(TempFolder folder, Action<string, Score> load, Score score)
    {
        load(SongPath(folder, "null.gp"), score);
        load(SongPath(folder, "empty.gp"), score);
        load(SongPath(folder, "good.gp"), score);
    }

    [Fact]
    public void TrackColours_AreReadPastEmptyEntries()
    {
        using var folder = new TempFolder("extras-colours");
        WriteFile(folder, "track-colours.json", "[null,{\"track\":0,\"colour\":1}]");
        var score = TestSongs.FromAlphaTex(Song);

        LoadEach(folder, new TrackColourStore(folder.Path).Load, score);

        Assert.Equal(1, TrackColours.Of(score.Tracks[0]));
    }

    [Fact]
    public void TrackRanges_AreReadPastEmptyEntries()
    {
        using var folder = new TempFolder("extras-ranges");
        WriteFile(folder, "track-ranges.json", "[null,{\"track\":0,\"low\":40,\"high\":70}]");
        var store = new TrackRangeStore(folder.Path);

        var score = TestSongs.FromAlphaTex(Song);

        LoadEach(folder, store.Load, score);

        Assert.Equal(new PitchRange(40, 70), TrackRanges.Of(score.Tracks[0]));
    }

    [Fact]
    public void Parts_AreReadPastEmptyEntries_AlsoOnesWithoutTracks()
    {
        using var folder = new TempFolder("extras-parts");
        WriteFile(folder, "song-parts.json", "[null,{\"name\":\"Bad\",\"tracks\":null},{\"name\":\"Solo\",\"tracks\":[0]}]", ",\"views\":{\"X\":null}");
        var store = new PartStore(folder.Path);
        var score = TestSongs.FromAlphaTex(Song);

        LoadEach(folder, store.Load, score);

        store.SaveParts(SongPath(folder, "again.gp"), score);
        string written = File.ReadAllText(Path.Combine(folder.Path, "song-parts.json"));
        Assert.Contains("Solo", written);
        Assert.DoesNotContain("Bad", written);
    }

    [Fact]
    public void PlayAlongAudio_IsReadPastEmptyEntries()
    {
        using var folder = new TempFolder("extras-audio");
        string songs = $"\"{KeyInJson(folder, "good.gp")}\":{{\"path\":\"C:\\\\Music\\\\band.mp3\",\"offset\":1.5}},\"{KeyInJson(folder, "null.gp")}\":null,\"{KeyInJson(folder, "empty.gp")}\":{{\"path\":null}}";
        File.WriteAllText(Path.Combine(folder.Path, "backing-audio.json"), "{\"version\":1,\"songs\":{" + songs + "}}");
        var store = new BackingAudioStore(folder.Path);

        Assert.Null(store.Load(SongPath(folder, "null.gp")));
        Assert.Null(store.Load(SongPath(folder, "empty.gp")));
        Assert.Equal(new BackingAudioEntry(@"C:\Music\band.mp3", 1.5), store.Load(SongPath(folder, "good.gp")));
    }
}
