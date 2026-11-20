using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Library;

/// <summary>The Library filters offer the tunings and keys found in the songs, each once and the key as the key rule writes it.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class FoundValuesTests
{
    private const string CMajorSong = "\\title \"C\" . :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |";
    private const string GMajorSong = "\\title \"G\" . :4 0.3 2.3 0.2 1.2 | 3.2 0.1 2.1 3.1 |";
    private const string TiedKeySong = "\\title \"T\" . :4 7.6 10.6 7.5 9.5 | 7.4 9.4 7.3 r |";

    [Fact]
    public void SongsWithTheSameTuningAndKey_ListThemOnce()
    {
        var found = new FoundValues();

        bool firstIsNew = found.Add(TestSongs.FromAlphaTex(CMajorSong));
        bool secondIsNew = found.Add(TestSongs.FromAlphaTex(CMajorSong));

        Assert.True(firstIsNew);
        Assert.False(secondIsNew);
        Assert.Equal(["Standard"], found.Tunings);
        Assert.Equal(["C/Am"], found.Keys);
    }

    [Fact]
    public void KeysAreListedByTheKeyRuleFromCUp_AndTuningsInAlphabeticalOrder()
    {
        var found = new FoundValues();
        found.Add(TestSongs.FromAlphaTex(GMajorSong));
        found.Add(TestSongs.FromAlphaTex(CMajorSong));
        found.Add(TestSongs.FromAlphaTex("\\title \"D\" \\tuning D2 A2 D3 G3 B3 E4 . :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |"));

        // The third song is tuned a step lower, so the same frets sound in another key (F/Dm).
        Assert.Equal(["C/Am", "F/Dm", "G/Em"], found.Keys);
        Assert.Equal(2, found.Tunings.Count);
        Assert.Equal(found.Tunings.Order(StringComparer.OrdinalIgnoreCase), found.Tunings);
    }

    [Fact]
    public void ASongWhoseKeyIsUnclear_AddsNoKey()
    {
        var found = new FoundValues();

        found.Add(TestSongs.FromAlphaTex(TiedKeySong));

        Assert.Empty(found.Keys);
        Assert.Equal(["Standard"], found.Tunings);
    }

    [Fact]
    public void DrumsAreNotATuning()
    {
        var found = new FoundValues();

        found.Add(TrackSongs.GuitarBassDrums());

        Assert.Equal(["Standard"], found.Tunings);
    }

    [Fact]
    public void Reader_ReadsTheFilesOnceEachSkipsABrokenOneAndReportsProgress()
    {
        using var temp = new TempFolder("found-values");
        string first = Path.Combine(temp.Path, "c.gp");
        string second = Path.Combine(temp.Path, "g.gp");
        string broken = Path.Combine(temp.Path, "broken.gp");
        File.WriteAllBytes(first, TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(CMajorSong)));
        File.WriteAllBytes(second, TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(GMajorSong)));
        File.WriteAllText(broken, "not a song");
        int lastDone = 0;

        var found = FoundValuesReader.Read([first, second, broken], (_, done, all) =>
        {
            Assert.Equal(3, all);
            lastDone = Math.Max(lastDone, done);
        }, CancellationToken.None);

        Assert.Equal(["C/Am", "G/Em"], found.Keys);
        Assert.Equal(3, lastDone);
    }

    [Fact]
    public void Reader_ReadsMidiSongsLikeARunDoes()
    {
        using var temp = new TempFolder("found-values");
        string file = Path.Combine(temp.Path, "c.mid");
        File.WriteAllBytes(file, MidiWriter.ToBytes(TestSongs.FromAlphaTex(CMajorSong)));

        var found = FoundValuesReader.Read([file], null, CancellationToken.None);
        var score = FoundValuesReader.OpenSong(file);

        Assert.Equal(["C/Am"], found.Keys);
        Assert.NotEmpty(score.Tracks);
    }

    [Fact]
    public void Reader_StopsWhenCancelled()
    {
        using var temp = new TempFolder("found-values");
        string file = Path.Combine(temp.Path, "c.gp");
        File.WriteAllBytes(file, TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(CMajorSong)));
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => FoundValuesReader.Read([file], null, cancel.Token));
    }
}
