using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>The Demo's numbers and its count of saved songs (owner, 2027-01-01: 5 songs in total on a PC).</summary>
public sealed class DemoLimitsTests : IDisposable
{
    private readonly TempFolder temp = new("demo-count");

    public void Dispose() => temp.Dispose();

    private string CountFile => Path.Combine(temp.Path, DemoSongCount.FileName);

    private DemoSongCount NewCount(bool isDemo = true) => new(temp.Path, isDemo);

    private string Song(string name, string content)
    {
        string path = Path.Combine(temp.Path, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private static PlaceTaken Take(DemoSongCount count, string songPath) => count.Take(DemoSongCount.IdOf(songPath));

    [Fact]
    public void TheNumbersAreTheOwners()
    {
        Assert.Equal((5, 10), (DemoLimits.SongsInTotal, DemoLimits.SongsInPreview));
        Assert.Equal(
            "The catalogue is part of the full version (one payment, free updates, 14-day refund): https://s070s.itch.io/scoreshaper",
            DemoLimits.FeatureSentence(FullVersionFeature.Catalogue));
        Assert.All(Enum.GetValues<FullVersionFeature>(), feature => Assert.Contains("is part of the full version", DemoLimits.FeatureSentence(feature)));
    }

    [Theory]
    [InlineData(0, "Demo: 0 of 5 songs used.")]
    [InlineData(3, "Demo: 3 of 5 songs used.")]
    [InlineData(5, "Demo: 5 of 5 songs used. You can process the songs you used again as often as you like. The full version has no such limit.")]
    public void TheStartPage_SaysTheCount(int used, string expected)
    {
        Enumerable.Range(0, used).ToList().ForEach(number => NewCount().Take($"1-{number}"));

        Assert.Equal(expected, DemoLimits.StartPageLine(NewCount().Read()));
        Assert.Equal("no count", DemoLimits.StartPageLine(new DemoCount([], 5, "no count")));
    }

    [Fact]
    public void FiveSongsTakeFivePlaces_ASixthGetsNone_AndTheCountStaysAfterARestart()
    {
        var songs = Enumerable.Range(1, 6).Select(number => Song($"{number}.gp", $"song {number}")).ToList();

        var taken = songs.Select(song => Take(NewCount(), song)).ToList();

        Assert.Equal([.. Enumerable.Repeat(PlaceTaken.New, 5), PlaceTaken.None], taken);
        var count = NewCount().Read();
        Assert.Equal((5, 0, ""), (count.Used, count.Left, count.Problem));
    }

    [Fact]
    public void TheSameSongUnderAnotherNameOrFolder_TakesNoNewPlace()
    {
        var count = NewCount();
        Take(count, Song("a.gp", "one song"));
        string renamed = Song(Path.Combine("elsewhere", "b.gp"), "one song");

        Assert.Equal(PlaceTaken.Had, Take(count, renamed));
        Assert.Equal(1, count.Read().Used);
        Assert.True(count.Read().Has(renamed));
        Assert.False(count.Read().Has(Song("c.gp", "two song"))); // as long as the counted one
        Assert.False(count.Read().Has(Path.Combine(temp.Path, "missing.gp")));
    }

    [Fact]
    public void ASongOfWhichNothingWasSaved_GivesItsPlaceBack()
    {
        var count = NewCount();
        string song = Song("a.gp", "a song");
        Take(count, song);

        count.GiveBack(DemoSongCount.IdOf(song));

        Assert.Equal(5, count.Read().Left);
    }

    [Fact]
    public void ASongFromAudio_SharesThePlaceOfItsSoundFile()
    {
        var count = NewCount();
        string sound = Song("riff.wav", "a sound");
        string saved = Song("riff.gp", "the song made from it");
        Take(count, sound);

        count.Keep(DemoSongCount.IdOf(saved), DemoSongCount.IdOf(sound));

        Assert.Equal(1, count.Read().Used);
        Assert.Equal((PlaceTaken.Had, PlaceTaken.Had), (Take(count, saved), Take(count, sound)));
    }

    [Fact]
    public async Task TwoThatCountAtTheSameTime_LoseNoPlace()
    {
        const int songs = 24;

        await Task.WhenAll(Enumerable.Range(0, songs).Select(number => Task.Run(() => new DemoSongCount(temp.Path, isDemo: true, places: songs).Take($"1-{number}"))));

        Assert.Equal(songs, NewCount().Read().Used);
    }

    [Fact]
    public void ALockedCountFile_GivesTheSentence_AndNoPlace()
    {
        var count = NewCount();
        Take(count, Song("a.gp", "a song"));
        using var held = new FileStream(CountFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var read = count.Read();

        Assert.Equal(PlaceTaken.CountNotKept, Take(count, Song("b.gp", "another song")));
        Assert.Equal(0, read.Left);
        Assert.StartsWith("ScoreShaper cannot read or write the list of the songs the Demo saved, and without it the Demo saves nothing: ", read.Problem, StringComparison.Ordinal);
        Assert.Contains(CountFile, read.Problem);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"version\":1}")]
    [InlineData("{\"version\":1,\"songs\":[[]]}")]
    [InlineData("{\"version\":1,\"songs\":[1]}")]
    public void ADamagedCountFile_IsKeptAsACopy_AndCountingStartsAgain(string content)
    {
        File.WriteAllText(CountFile, content);

        Assert.Equal(PlaceTaken.New, Take(NewCount(), Song("a.gp", "a song")));

        Assert.Equal(1, NewCount().Read().Used);
        string copy = Assert.Single(Directory.GetFiles(temp.Path, "demo-songs.damaged-*"));
        Assert.Equal(content, File.ReadAllText(copy));
    }

    [Fact]
    public void TheFullVersion_CountsNothing_AndWritesNoFile()
    {
        var count = NewCount(isDemo: false);

        count.Take("1-a");
        count.Keep("1-b");
        count.GiveBack("1-a");

        Assert.False(count.IsLimited);
        Assert.Equal((0, ""), (count.Read().Used, count.Read().Problem));
        Assert.Empty(Directory.GetFileSystemEntries(temp.Path));
        Assert.Equal(ProductInfo.IsDemo, new DemoSongCount(temp.Path).IsLimited);
    }
}
