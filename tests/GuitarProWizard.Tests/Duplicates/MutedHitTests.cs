using AlphaTab.Model;
using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Duplicates;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using static GuitarProWizard.Tests.Duplicates.DuplicateTestHelpers;

namespace GuitarProWizard.Tests.Duplicates;

/// <summary>A muted hit (x) has no pitch: the fret number under it is never compared.</summary>
[Collection("Duplicates")]
public class MutedHitTests
{
    // Bar 1: an octave chord with a muted open string in the middle. Bar 2: the same chord two frets higher.
    private const string MovedRiff = "\\title \"T\" . :1 (4.6 0.5{x} 6.4) | (6.6 0.5{x} 8.4) |";

    private static readonly MatchSettings Transposed = new() { TransposedCopiesMatch = true };

    private static bool BarsMatch(string song, MatchSettings match) =>
        new PatternMatcher(ReadMusic(TestSongs.FromAlphaTex(song), match), match).SameMusic([0], [1]);

    private static string KeyOfBar(string song, int bar, MatchSettings match)
    {
        Score score = TestSongs.FromAlphaTex(song);
        return PartFingerprint.MusicKey(MusicReader.Read(score, [0], match.Compare), [bar], score, match);
    }

    [Fact]
    public void AMovedRiffWithAnOpenMutedString_IsTheSameOnlyWhenCopiesMayBeMoved()
    {
        Assert.True(BarsMatch(MovedRiff, Transposed));
        Assert.False(BarsMatch(MovedRiff, new MatchSettings()));
        Assert.Equal(KeyOfBar(MovedRiff, 0, Transposed), KeyOfBar(MovedRiff, 1, Transposed));
        var matcher = new PatternMatcher(ReadMusic(TestSongs.FromAlphaTex(MovedRiff), Transposed), Transposed);
        Assert.Equal(matcher.BarKey(0, 0), matcher.BarKey(0, 1));
    }

    [Fact]
    public void TheHiddenFretUnderAnX_CountsForNothing()
    {
        const string Song = "\\title \"T\" . :4 0.5{x} 3.6 3.6 3.6 | 5.5{x} 3.6 3.6 3.6 |";

        Assert.True(BarsMatch(Song, new MatchSettings()));
        Assert.Equal(KeyOfBar(Song, 0, new MatchSettings()), KeyOfBar(Song, 1, new MatchSettings()));
    }

    [Theory]
    [InlineData(CompareMode.NotesAndRhythm)]
    [InlineData(CompareMode.Exact)]
    public void MutedHits_AreNotTheSameMusicAsRingingNotes_AndABarOfThemIsNotEmpty(CompareMode compare)
    {
        const string Song = "\\title \"T\" . :4 0.6{x} 0.6{x} 0.6{x} 0.6{x} | 0.6 0.6 0.6 0.6 |";
        var match = new MatchSettings { Compare = compare, TransposedCopiesMatch = true };

        Assert.False(BarsMatch(Song, match));
        Assert.NotEqual(KeyOfBar(Song, 0, match), KeyOfBar(Song, 1, match));
        var muted = ReadMusic(TestSongs.FromAlphaTex(Song), match).Tracks[0].Bars[0].Notes;
        Assert.Equal(4, muted.Count);
        Assert.All(muted, note => Assert.True(note.IsMuted));
    }

    [Fact]
    public void CompareSongs_SeesNoDifferenceBetweenTwoHiddenFrets_AndOneBetweenAnXAndANote()
    {
        Score first = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6{x} 3.6 3.6 3.6 | 0.6{x} 3.6 3.6 3.6 |");
        Score second = TestSongs.FromAlphaTex("\\title \"T\" . :4 5.6{x} 3.6 3.6 3.6 | 0.6 3.6 3.6 3.6 |");

        var difference = Assert.Single(SongCompare.Find(first, second).Differences);

        Assert.Equal((2, "pitch differs"), (difference.BarNumber, difference.What));
    }
}
