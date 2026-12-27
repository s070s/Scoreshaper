using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The colours, pitch ranges and parts kept beside a song file stay with their tracks when another program changed the file (SS-QB12-C08-C02).</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class TrackMarksTests : IDisposable
{
    private const int LowestRange = 40;

    private readonly TempFolder folder = new("trackmarks");

    public void Dispose() => folder.Dispose();

    private static Score Song(string tracks) =>
        TestSongs.FromAlphaTex("\\title \"T\" . " + string.Join(" ", tracks.Split(',').Select(name => $"\\track \"{name}\" :4 1.6 2.6 3.6 4.6 |")));

    private string SongPath => Path.Combine(folder.Path, "a.gp");

    // Track number i gets colour i, a range from 40 + i and a part "P i" of its own.
    private void KeepAll(Score score)
    {
        foreach (var track in score.Tracks)
        {
            int number = (int)track.Index;
            TrackColours.Set(track, number);
            TrackRanges.Set(track, new PitchRange(LowestRange + number, 80));
            Assert.Equal("", SongParts.Add(score, $"P {number}", out var part));
            part!.Tracks.Clear();
            part.Tracks.Add(track);
        }

        new TrackColourStore(folder.Path).Save(SongPath, score);
        new TrackRangeStore(folder.Path).Save(SongPath, score);
        new PartStore(folder.Path).Save(SongPath, score);
    }

    private void AssertKept(Score opened, string expected)
    {
        new TrackColourStore(folder.Path).Load(SongPath, opened);
        new TrackRangeStore(folder.Path).Load(SongPath, opened);
        new PartStore(folder.Path).Load(SongPath, opened);

        var colours = opened.Tracks.Select(track => TrackColours.Of(track) is { } colour ? $"{colour}" : "-");
        var ranges = opened.Tracks.Select(track => TrackRanges.Custom(track) is { } range ? $"{range.Low - LowestRange}" : "-");
        var parts = opened.Tracks.Select(track => SongParts.Of(opened).SingleOrDefault(part => part.Tracks.Contains(track)) is { } part ? part.Name[2..] : "-");
        Assert.Equal(expected, string.Join(" ", colours));
        Assert.Equal(expected, string.Join(" ", ranges));
        Assert.Equal(expected, string.Join(" ", parts));
        Assert.Equal(expected.Split(' ').Count(value => value != "-"), SongParts.Of(opened).Count);
    }

    [Theory]
    [InlineData("Bass,Drums", "Guitar,Bass,Drums", "- 0 1")]
    [InlineData("Bass,Drums", "Drums,Bass", "1 0")]
    [InlineData("Bass,Drums", "Drums", "1")]
    [InlineData("Bass,Drums", "Bass,Kit", "0 1")]
    [InlineData("Bass,Drums", "Piano,Bass", "- 0")]
    [InlineData("Guitar,Guitar", "Voice,Guitar,Guitar", "- 0 1")]
    [InlineData("Guitar,Guitar,Bass", "Guitar,Bass", "- 2")]
    [InlineData("Guitar,Guitar", "Lead,Guitar", "- -")]
    [InlineData("Bass,Drums", "Bass,Drums", "0 1")]
    public void AnEntry_FollowsItsTrack_OrIsLeftOut(string saved, string opened, string expected)
    {
        KeepAll(Song(saved));

        AssertKept(Song(opened), expected);
    }

    [Fact]
    public void ListsOfAnEarlierVersion_WithoutNames_GoByTheNumber()
    {
        Directory.CreateDirectory(folder.Path);
        string key = Path.GetFullPath(SongPath).ToUpperInvariant().Replace("\\", "\\\\");
        string start = "{\"version\":1,\"songs\":{\"" + key + "\":";
        File.WriteAllText(Path.Combine(folder.Path, "track-colours.json"), start + "[{\"track\":1,\"colour\":1}]}}");
        File.WriteAllText(Path.Combine(folder.Path, "track-ranges.json"), start + "[{\"track\":1,\"low\":41,\"high\":80}]}}");
        File.WriteAllText(Path.Combine(folder.Path, "song-parts.json"), start + "[{\"name\":\"P 1\",\"tracks\":[1]}]}}");

        AssertKept(Song("Guitar,Bass"), "- 1");
    }
}
