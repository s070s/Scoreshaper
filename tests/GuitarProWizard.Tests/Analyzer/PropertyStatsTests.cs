using GuitarProWizard.Core.Analyzer;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Analyzer;

/// <summary>The statistics of a property against values worked out by hand.</summary>
[Collection(AlphaTabCollection.Name)]
public class PropertyStatsTests
{
    private static NoteTable Table(string tex) => NoteTable.Read(TestSongs.FromAlphaTex(tex));

    [Fact]
    public void LowestToMostCommon_AndTheSpread_AreAsWorkedOutByHand()
    {
        // Frets 0, 2, 2, 4, 7, 7, 8, 10: the sum is 40; the squares of the distances to 5 add up to 25+9+9+1+4+4+9+25 = 86.
        var stats = PropertyStats.Of(Table(":8 0.3 2.3 2.3 4.3 7.3 7.3 8.3 10.3"), NoteProperty.Fret)!;

        Assert.Equal((8.0, 0.0, 10.0, 5.0, 5.0, 5.5), (stats.Total, stats.Lowest, stats.Highest, stats.Average, stats.Midpoint, stats.Median));
        Assert.Equal([2, 7], stats.MostCommon);
        Assert.Equal(86 / 8.0, stats.Variance, 9);
        Assert.Equal(Math.Sqrt(86 / 8.0), stats.Spread, 9);
        // Place 0.25 * 7 = 1.75 lies between the second and the third value, 0.9 * 7 = 6.3 between 8 and 10.
        Assert.Equal((2.0, 8.6, 0.0, 10.0), (stats.Percentile(25), Math.Round(stats.Percentile(90), 9), stats.Percentile(0), stats.Percentile(100)));
        Assert.Equal(("", "by notes"), (stats.ShapeWords, stats.Label));
    }

    [Fact]
    public void OneNote_AndNoNote()
    {
        var one = PropertyStats.Of(Table("3.5.1"), NoteProperty.Pitch)!;
        Assert.Equal((48.0, 48.0, 48.0, 48.0, 0.0), (one.Lowest, one.Highest, one.Average, one.Median, one.Spread));
        Assert.Equal("", one.ShapeWords);

        Assert.Null(PropertyStats.Of(Table("r.1"), NoteProperty.Pitch));
        Assert.Null(PropertyStats.Of(Table("""\track "D" \instrument percussion :1 36"""), NoteProperty.Pitch));
    }

    [Theory]
    [InlineData("0 0 0 0 1 1 1 2 2 3 0 0 0 0 1 1 1 2 12 12", "mostly low, some much higher")]
    [InlineData("12 12 12 12 11 11 11 10 10 9 12 12 12 12 11 11 11 10 0 0", "mostly high, some much lower")]
    [InlineData("1 2 3 4 5 1 2 3 4 5 1 2 3 4 5 1 2 3 4 5", "even")]
    public void TheShape_IsSaidInWords(string frets, string words)
    {
        string notes = string.Join(' ', frets.Split(' ').Select(fret => fret + ".3"));
        Assert.Equal(words, PropertyStats.Of(Table("\\ts 20 16 :16 " + notes), NoteProperty.Fret)!.ShapeWords);
    }

    [Fact]
    public void TheTempo_IsWeighedByTheTimeItLasts_AlsoThroughRests()
    {
        var table = Table("\\tempo 100 . 3.5.1 | \\tempo 200 3.5.1 | r.1 | 3.5.4 r.4 r.2");

        // 2.4 s at 100 and 3.6 s at 200.
        var byTime = PropertyStats.Of(table, NoteProperty.Tempo, isByTime: true)!;
        Assert.Equal((160.0, 200.0, "by time, close"), (Math.Round(byTime.Average, 6), byTime.Median, byTime.Label));
        Assert.Equal(6, byTime.Total, 6);
        Assert.Equal(500 / 3.0, PropertyStats.Of(table, NoteProperty.Tempo)!.Average, 6);
        Assert.Equal(200, PropertyStats.Of(table, NoteProperty.Tempo, new CountScope(FirstBar: 1), isByTime: true)!.Average);
    }

    [Fact]
    public void ALongNote_CountsMoreByTime()
    {
        var table = Table("0.3.2{d} 4.3.4");

        Assert.Equal(2, PropertyStats.Of(table, NoteProperty.Fret)!.Average);
        var byTime = PropertyStats.Of(table, NoteProperty.Fret, isByTime: true)!;
        Assert.Equal((1.0, 0.0, 0.0, "by time"), (byTime.Average, byTime.Median, byTime.MostCommon.Single(), byTime.Label));
    }

    [Theory]
    [InlineData(":4 3.5 0.4 2.4 3.4", 1, 0)]
    [InlineData(":4 (3.5 2.4) 0.4 (3.5 2.4 0.3) 3.4", 3, 0)]
    [InlineData("3.5.1 | :8 3.5{tu 3} 3.5{tu 3} 3.5{tu 3} r.2{d}", 1, 0)]
    [InlineData("""\track "A" 3.5.1 | -.5.1 \track "B" r.1 | 0.3.4 r.4 r.2""", 2, 1)]
    public void MostNotesAtOnce_CountsHeldOnes_ButNotTouchingOnes(string tex, int notes, int bar)
    {
        var most = NotesAtOnce.Most(Table(tex))!;
        Assert.Equal((notes, bar), (most.Notes, most.Bar));
    }

    [Fact]
    public void MostNotesAtOnce_OfNothing_IsNothing() => Assert.Null(NotesAtOnce.Most(Table("r.1")));

    [Theory]
    [InlineData(NoteProperty.Pitch, false)]
    [InlineData(NoteProperty.Loudness, true)]
    [InlineData(NoteProperty.Tempo, true)]
    public void AFolder_HasTheValuesOfOneLongSong(NoteProperty property, bool isByTime)
    {
        string[] songs = ["3.5.4 0.4.8 2.4.8 7.3.2 | 5.3.1", "5.4.2 (7.4 5.3).2", "0.6.16 r.16 r.8 r.4 1.6.2"];
        var folder = new ValueCounts(property, isByTime);
        foreach (string song in songs)
        {
            folder.Add(ValueCounts.Of(Table(song), property, CountScope.WholeSong, isByTime));
        }

        var joined = PropertyStats.Of(folder)!;
        var whole = PropertyStats.Of(Table(string.Join(" | ", songs)), property, isByTime: isByTime)!;

        Assert.Equal((whole.Lowest, whole.Highest, whole.Median, whole.Percentile(90)), (joined.Lowest, joined.Highest, joined.Median, joined.Percentile(90)));
        Assert.Equal((whole.Total, whole.Average, whole.Variance), (joined.Total, joined.Average, joined.Variance));
        Assert.Equal(whole.MostCommon, joined.MostCommon);
        Assert.Throws<ArgumentException>(() => folder.Add(new ValueCounts(property, !isByTime)));
    }
}
