using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Settings;
using static GuitarProWizard.Tests.Duplicates.DuplicateTestHelpers;

namespace GuitarProWizard.Tests.Duplicates;

// One collection: alphaTab's first settings load is not safe to run on several threads at once.
[Collection("Duplicates")]
public class PatternFinderTests
{
    [Fact]
    public void Find_ListsEveryOccurrenceIncludingFirstCopy()
    {
        var settings = Settings(2, 4);
        var music = ReadMusic(TestSongs.FromBarFrets(0, 2, 5, 0, 2, 7, 0, 2), settings);

        var patterns = PatternFinder.Find(music, settings);

        Assert.Equal(
            [new("P1", 0, 2, -1, 0), new("P1", 3, 2, -1, 0), new PatternOccurrence("P1", 6, 2, -1, 0)],
            patterns);
    }

    [Fact]
    public void Find_NumbersPatternsByFirstAppearance()
    {
        var settings = Settings(2, 2);
        var music = ReadMusic(TestSongs.FromBarFrets(0, 2, 5, 7, 5, 7, 0, 2), settings);

        var patterns = PatternFinder.Find(music, settings);

        Assert.Equal(["P1", "P2", "P2", "P1"], patterns.OrderBy(pattern => pattern.StartBar).Select(pattern => pattern.PatternId));
    }

    [Fact]
    public void Find_PrefersLongestBlock()
    {
        var settings = Settings(1, 4);
        var music = ReadMusic(TestSongs.FromBarFrets(0, 0, 5, 5, 0, 0, 5, 5), settings);

        var patterns = PatternFinder.Find(music, settings);

        Assert.Equal(2, patterns.Count);
        Assert.All(patterns, pattern => Assert.Equal(4, pattern.BarCount));
    }

    [Fact]
    public void Find_EmptyBarsAreNotPatterns()
    {
        var settings = Settings(1, 4);
        var music = ReadMusic(TestSongs.FromBarFrets(-1, -1, -1, -1), settings);

        Assert.Empty(PatternFinder.Find(music, settings));
    }

    [Fact]
    public void Find_TransposedCopyHasShift()
    {
        var settings = new MatchSettings { TransposedCopiesMatch = true };
        var music = ReadMusic(TestSongs.FromBarFrets(0, 2, 3, 5), settings);

        var patterns = PatternFinder.Find(music, settings);

        Assert.Equal([new("P1", 0, 2, -1, 0), new PatternOccurrence("P1", 2, 2, -1, 3)], patterns);
    }

    [Fact]
    public void Find_AcrossTracks_ReportsTrackIndexes()
    {
        var music = Song(
            Track(3, false, QuarterBar(40), QuarterBar(45), QuarterBar(47), QuarterBar(50)),
            Track(5, false, QuarterBar(30), QuarterBar(31), QuarterBar(40), QuarterBar(45)));
        var settings = new MatchSettings { MatchAcrossTracks = true, MinimumPatternBars = 2 };

        var patterns = PatternFinder.Find(music, settings);

        Assert.Equal([new("P1", 0, 2, 3, 0), new PatternOccurrence("P1", 2, 2, 5, 0)], patterns);
    }

    [Theory]
    [InlineData(100)]
    [InlineData(90)]
    public void Find_LargeSongIsFast(int similarityPercent)
    {
        const int barCount = 320;
        const int trackCount = 10;
        // Wide: only against work that has become far slower, never against a busy PC.
        const int maximumSeconds = 30;
        // Bars follow a 12-bar riff with a unique bar every 7th bar, so there are both repeats and breaks.
        var tracks = Enumerable.Range(0, trackCount)
            .Select(track => Track(track, false, Enumerable.Range(0, barCount)
                .Select(bar => QuarterBar(bar % 7 == 0 ? 20 + bar % 90 : 40 + track + bar % 12))
                .ToArray()))
            .ToArray();
        var settings = new MatchSettings { SimilarityPercent = similarityPercent };
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        var patterns = PatternFinder.Find(Song(tracks), settings);

        Assert.NotEmpty(patterns);
        Assert.True(stopwatch.Elapsed.TotalSeconds < maximumSeconds, $"took {stopwatch.Elapsed.TotalSeconds:F1} s");
    }

    [Fact]
    public void Find_SimilarityBelowFullFindsNearlySameBlocks()
    {
        var score = TestSongs.FromAlphaTex(
            "\\title \"T\" . :4 0.6 0.6 0.6 0.6 | 5.6 5.6 5.6 5.6 | 0.6 0.6 0.6 2.6 | 5.6 5.6 5.6 5.6 |");
        var settings = new MatchSettings { SimilarityPercent = 75 };

        var patterns = PatternFinder.Find(ReadMusic(score, settings), settings);

        Assert.Equal([new("P1", 0, 2, -1, 0), new PatternOccurrence("P1", 2, 2, -1, 0)], patterns);
    }
}
