using GuitarProWizard.Core.Duplicates;
using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Settings;
using static GuitarProWizard.Tests.Duplicates.DuplicateTestHelpers;

namespace GuitarProWizard.Tests.Duplicates;

// One collection: alphaTab's first settings load is not safe to run on several threads at once.
[Collection("Duplicates")]
public class PatternMatcherTests
{
    [Fact]
    public void NotesAndRhythm_SameNotesMatch_DifferentPitchOrRhythmDoNot()
    {
        var score = TestSongs.FromAlphaTex(
            "\\title \"T\" . :4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 | :2 0.6 0.6 |");
        var settings = Settings();
        var matcher = new PatternMatcher(ReadMusic(score, settings), settings);

        Assert.True(matcher.SameMusic([0], [1]));
        Assert.False(matcher.SameMusic([0], [2]));
        Assert.False(matcher.SameMusic([0], [3]));
        Assert.False(matcher.SameMusic([0], [0, 1]));
    }

    [Fact]
    public void TransposedCopies_AllTracksMustMoveTogether()
    {
        // Bar 1: guitar 40, bass 28. Bar 2: both up 2. Bar 3: guitar up 2, bass up 7.
        var music = Song(
            Track(0, false, QuarterBar(40), QuarterBar(42), QuarterBar(42)),
            Track(1, false, QuarterBar(28), QuarterBar(30), QuarterBar(35)));
        var matcher = new PatternMatcher(music, new MatchSettings { TransposedCopiesMatch = true });

        Assert.True(matcher.SameMusic([0], [1]));
        Assert.False(matcher.SameMusic([0], [2]));
    }

    [Fact]
    public void AcrossTracks_DrumSoundsNeverMatchPitches()
    {
        // Kick drum (sound 36) and a bass C2 (pitch 36) in the same rhythm.
        var music = Song(Track(0, true, QuarterBar(36)), Track(1, false, QuarterBar(36)));
        var matcher = new PatternMatcher(music, new MatchSettings { MatchAcrossTracks = true });

        Assert.False(matcher.Compare(0, [0], 1, [0]).IsSame);
    }

    [Fact]
    public void Exact_ComparesTechniques_NotesAndRhythmMusicHasNone()
    {
        var music = Song(Track(0, false, QuarterBar(40, "palm mute"), QuarterBar(40, ""), QuarterBar(40, "palm mute")));
        var matcher = new PatternMatcher(music, new MatchSettings { Compare = CompareMode.Exact });

        Assert.False(matcher.SameMusic([0], [1]));
        Assert.True(matcher.SameMusic([0], [2]));
    }

    [Fact]
    public void Exact_ReadFromScore_SameNotesStillMatch()
    {
        var score = TestSongs.FromBarFrets(3, 3);
        var settings = new MatchSettings { Compare = CompareMode.Exact };
        var matcher = new PatternMatcher(ReadMusic(score, settings), settings);

        Assert.True(matcher.SameMusic([0], [1]));
    }

    [Fact]
    public void TransposedCopies_MatchOnlyWhenTurnedOn()
    {
        var score = TestSongs.FromBarFrets(0, 2, 3, 5);
        var off = Settings();
        var transposed = new MatchSettings { TransposedCopiesMatch = true };
        var octave = new MatchSettings { OctaveCopiesMatch = true };

        Assert.False(new PatternMatcher(ReadMusic(score, off), off).SameMusic([0, 1], [2, 3]));
        var match = new PatternMatcher(ReadMusic(score, transposed), transposed).Compare(
            PatternMatcher.AllTracks, [0, 1], PatternMatcher.AllTracks, [2, 3]);
        Assert.True(match.IsSame);
        Assert.Equal(3, match.Shift);
        Assert.False(new PatternMatcher(ReadMusic(score, octave), octave).SameMusic([0, 1], [2, 3]));
    }

    [Fact]
    public void TransposedCopies_ShiftIsMeasuredOverWholeBlock()
    {
        var score = TestSongs.FromBarFrets(0, 2, 3, 6);
        var transposed = new MatchSettings { TransposedCopiesMatch = true };

        Assert.False(new PatternMatcher(ReadMusic(score, transposed), transposed).SameMusic([0, 1], [2, 3]));
    }

    [Fact]
    public void OctaveCopies_MatchWholeOctavesOnly()
    {
        var score = TestSongs.FromBarFrets(0, 2, 12, 14, 7, 9);
        var octave = new MatchSettings { OctaveCopiesMatch = true };
        var matcher = new PatternMatcher(ReadMusic(score, octave), octave);
        var off = Settings();

        Assert.True(matcher.SameMusic([0, 1], [2, 3]));
        Assert.False(matcher.SameMusic([0, 1], [4, 5]));
        Assert.False(new PatternMatcher(ReadMusic(score, off), off).SameMusic([0, 1], [2, 3]));
    }

    [Fact]
    public void Similarity_ThreeOfFourNotesIsSeventyFivePercent()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 2.6 |");

        Assert.True(Matches(score, 75));
        Assert.False(Matches(score, 80));
        Assert.False(Matches(score, 100));
    }

    [Fact]
    public void EmptyBars_MatchEachOther()
    {
        var score = TestSongs.FromBarFrets(0, -1, 0, -1);
        var settings = Settings();

        Assert.True(new PatternMatcher(ReadMusic(score, settings), settings).SameMusic([0, 1], [2, 3]));
    }

    [Fact]
    public void DrumTracks_AreNeverTransposed()
    {
        var drums = Song(Track(0, true, QuarterBar(36), QuarterBar(38)));
        var guitar = Song(Track(0, false, QuarterBar(36), QuarterBar(38)));
        var transposed = new MatchSettings { TransposedCopiesMatch = true };

        Assert.False(new PatternMatcher(drums, transposed).SameMusic([0], [1]));
        Assert.True(new PatternMatcher(guitar, transposed).SameMusic([0], [1]));
    }

    [Fact]
    public void AcrossTracks_BlockOnOneTrackMatchesBlockOnAnother()
    {
        var music = Song(
            Track(0, false, QuarterBar(40), QuarterBar(45)),
            Track(1, false, QuarterBar(30), QuarterBar(40)));
        var matcher = new PatternMatcher(music, new MatchSettings { MatchAcrossTracks = true });

        Assert.True(matcher.Compare(0, [0], 1, [1]).IsSame);
        Assert.False(matcher.Compare(0, [1], 1, [1]).IsSame);
    }

    [Fact]
    public void BarsOfAnotherTimeSignature_AreNotTheSameMusic_AlsoWhenSilent()
    {
        var score = TestSongs.FromAlphaTex(
            "\\title \"T\" . \\ts 3 4 :4 0.6 0.6 0.6 | \\ts 4 4 0.6 0.6 0.6 r | 0.6 0.6 0.6 r | \\ts 7 8 r | \\ts 4 4 0.6 0.6 0.6 r | r |");
        var settings = Settings();
        var matcher = new PatternMatcher(ReadMusic(score, settings), settings);

        Assert.False(matcher.SameMusic([0], [1]));
        Assert.True(matcher.SameMusic([1], [2]));
        Assert.False(matcher.SameMusic([2, 3], [4, 5]));
        Assert.NotEqual(matcher.BarKey(0, 0), matcher.BarKey(0, 1));
        Assert.Equal(matcher.BarKey(0, 1), matcher.BarKey(0, 2));
    }

    private static bool Matches(AlphaTab.Model.Score score, int similarityPercent)
    {
        var settings = new MatchSettings { SimilarityPercent = similarityPercent };
        return new PatternMatcher(ReadMusic(score, settings), settings).SameMusic([0], [1]);
    }

    [Fact]
    public void SimilarityBelowFull_ABlockWhoseBarsEachReachTheShareMatches()
    {
        // Every bar of the second block has three of the four notes of its partner.
        var score = TestSongs.FromAlphaTex(
            "\\title \"T\" . :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 | 0.6 0.6 0.6 1.6 | 2.6 2.6 2.6 3.6 |");
        var settings = new MatchSettings { SimilarityPercent = 75 };
        var matcher = new PatternMatcher(ReadMusic(score, settings), settings);

        Assert.True(matcher.SameMusic([0, 1], [2, 3]));
    }

    [Fact]
    public void ARiffWhoseSecondCopyIsFollowedByAGraceNote_IsStillARepeat()
    {
        const string First = "0.6 2.6 3.6 5.6";
        const string Second = "5.6 3.6 2.6 0.6";
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . :4 {First} | {Second} | {First} | {Second} | 7.6.32{{gr}} 0.6.4 2.6 3.6 5.6 |");
        var settings = Settings();

        Assert.True(new PatternMatcher(ReadMusic(score, settings), settings).SameMusic([0, 1], [2, 3]));
    }

    [Fact]
    public void ADoubledNoteOfTwoLengths_WithTheVoicesSwapped_IsARepeatAndTheSamePart()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6 r r r | :2 3.6 r | \\voice :2 3.6 r | :4 3.6 r r r |");
        var settings = Settings();
        var music = ReadMusic(score, settings);

        Assert.True(new PatternMatcher(music, settings).SameMusic([0], [1]));
        Assert.Equal(PartFingerprint.MusicKey(music, [0], score, settings), PartFingerprint.MusicKey(music, [1], score, settings));
    }
}
