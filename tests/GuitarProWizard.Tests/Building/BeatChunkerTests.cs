using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Export;
using GuitarProWizard.Tests.Loading;

namespace GuitarProWizard.Tests.Building;

public class BeatChunkerTests
{
    private static List<(double Start, double Length, double Pitch)> NoteTimes(Score score) =>
        score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices)
            .SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes.Select(note => (beat.AbsolutePlaybackStart, beat.PlaybackDuration, note.RealValue)))
            .Order().ToList();

    [Fact]
    public void Cut_MakesTwoBeatBarsAndKeepsEveryNoteWhereItWas()
    {
        var score = TestSongs.FromAlphaTex("\\track \"G\" :4 0.6 2.6 3.6 5.6 | 7.6.2 8.6.2 |");
        var before = NoteTimes(score);

        var song = BeatChunker.Cut(score, 2, [0]);

        Assert.Equal(4, score.MasterBars.Count);
        Assert.All(score.MasterBars, masterBar => Assert.Equal((2.0, 4.0), (masterBar.TimeSignatureNumerator, masterBar.TimeSignatureDenominator)));
        Assert.Equal(before, NoteTimes(score));
        Assert.Equal(["beats 1-2", "beats 3-4", "beats 1-2", "beats 3-4"], song.Chunks.Select(chunk => chunk.Label));
        Assert.Equal([0, 0, 1, 1], song.Chunks.Select(chunk => chunk.OriginalBar));
        Assert.Empty(song.Warnings);
    }

    [Theory]
    [InlineData(6, 8, 1440)]
    [InlineData(9, 8, 1440)]
    [InlineData(12, 8, 1440)]
    [InlineData(3, 8, 960)]
    [InlineData(7, 8, 960)]
    [InlineData(4, 4, 960)]
    [InlineData(6, 4, 960)]
    public void BeatTicksFor_IsADottedQuarterOnlyIn6_8And9_8And12_8(int numerator, int denominator, int expectedTicks)
    {
        Assert.Equal(expectedTicks, BeatChunker.BeatTicksFor(numerator, denominator));
    }

    [Fact]
    public void Cut_OneBeatInSixEight_MakesTwoDottedQuarterPartsPerBar()
    {
        var score = TestSongs.FromAlphaTex("\\track \"G\" \\ts 6 8 :8 0.6 2.6 3.6 5.6 7.6 8.6 | 0.6 2.6 3.6 5.6 7.6 8.6 |");
        var before = NoteTimes(score);

        var song = BeatChunker.Cut(score, 1, [0]);

        Assert.Equal(4, score.MasterBars.Count);
        Assert.All(score.MasterBars, masterBar => Assert.Equal((3.0, 8.0), (masterBar.TimeSignatureNumerator, masterBar.TimeSignatureDenominator)));
        Assert.Equal(["beat 1", "beat 2", "beat 1", "beat 2"], song.Chunks.Select(chunk => chunk.Label));
        Assert.Equal(before, NoteTimes(score));
    }

    [Fact]
    public void Cut_TwoBeatsInTwelveEight_MakesTwoSixEightParts()
    {
        var score = TestSongs.FromAlphaTex("\\track \"G\" \\ts 12 8 :8 0.6 2.6 3.6 5.6 7.6 8.6 0.6 2.6 3.6 5.6 7.6 8.6 |");
        var before = NoteTimes(score);

        var song = BeatChunker.Cut(score, 2, [0]);

        Assert.Equal(2, score.MasterBars.Count);
        Assert.All(score.MasterBars, masterBar => Assert.Equal((6.0, 8.0), (masterBar.TimeSignatureNumerator, masterBar.TimeSignatureDenominator)));
        Assert.Equal(["beats 1-2", "beats 3-4"], song.Chunks.Select(chunk => chunk.Label));
        Assert.Equal(before, NoteTimes(score));
    }

    [Fact]
    public void Cut_ThreeBeatsInFourFour_LastBeatJoinsThePartBeforeIt()
    {
        var score = TestSongs.FromAlphaTex("\\track \"G\" :4 0.6 2.6 3.6 5.6 | 7.6 8.6 10.6 12.6 |");
        var before = NoteTimes(score);

        var song = BeatChunker.Cut(score, 3, [0]);

        // No 1-beat leftover: every bar stays one 4-beat part.
        Assert.Equal(2, score.MasterBars.Count);
        Assert.All(score.MasterBars, masterBar => Assert.Equal((4.0, 4.0), (masterBar.TimeSignatureNumerator, masterBar.TimeSignatureDenominator)));
        Assert.All(song.Chunks, chunk => Assert.True(chunk.IsWholeBar));
        Assert.Equal(before, NoteTimes(score));
    }

    [Fact]
    public void Cut_EightBeatsInThreeBeatParts_CutsOnlyWhereAFullPartRemains()
    {
        // 8 beats cut every 3: 3 + 3 + 2 becomes 3 + 5 (the last 2 beats join the second part).
        var score = TestSongs.FromAlphaTex("\\track \"G\" \\ts 8 4 :4 0.6 2.6 3.6 5.6 7.6 8.6 10.6 12.6 |");

        var song = BeatChunker.Cut(score, 3, [0]);

        Assert.Equal([3.0, 5.0], score.MasterBars.Select(masterBar => masterBar.TimeSignatureNumerator));
        Assert.Equal(["beats 1-3", "beats 4-8"], song.Chunks.Select(chunk => chunk.Label));
    }

    [Fact]
    public void Cut_NeverCutsAHeldNote()
    {
        // The half note on beat 2 sounds across beat 3, so this bar stays whole; the second bar is cut.
        var score = TestSongs.FromAlphaTex("\\track \"G\" :4 0.6 2.6.2 3.6 | 0.6 2.6 3.6 5.6 |");

        var song = BeatChunker.Cut(score, 2, [0]);

        Assert.Equal(3, score.MasterBars.Count);
        Assert.Equal(4, score.MasterBars[0].TimeSignatureNumerator);
        Assert.Equal("", song.Chunks[0].Label);
        Assert.Contains("1 cut was left out", Assert.Single(song.Warnings));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 4)]
    public void Cut_NeverCutsAHeldNoteThatAnOldFileWritesBarsOfBeatsLater(bool isHeld, int bars)
    {
        var last = new TestNote(1, 0) { Kind = isHeld ? (byte)2 : (byte)1 };
        TestBeat[] beats =
        [
            new TestBeat { Notes = [new TestNote(1, 5)] }, new TestBeat { Notes = [new TestNote(6, 0)] },
            new TestBeat { Notes = [new TestNote(6, 0)] }, new TestBeat { Notes = [last] },
        ];
        var score = ScoreReader.Load(new OldSongBuilder().Build([beats]));

        var song = BeatChunker.Cut(score, 1, [0]);

        Assert.Equal(bars, score.MasterBars.Count);
        if (isHeld)
        {
            Assert.Contains("3 cuts were left out", Assert.Single(song.Warnings));
        }
    }

    [Fact]
    public void Cut_NeverCutsATie()
    {
        var score = TestSongs.FromAlphaTex("\\track \"G\" :2 0.6 -.6 |");

        BeatChunker.Cut(score, 2, [0]);

        Assert.Single(score.MasterBars);
    }

    [Fact]
    public void Cut_SplitsRestsAndShortensDrumHits()
    {
        var score = TestSongs.FromAlphaTex(
            "\\track \"G\" :4 0.6 r.2 3.6.4 | \\track \"D\" \\instrument percussion :1 36 |");
        var guitarBefore = NoteTimes(score).Where(note => note.Pitch > 36).ToList();

        BeatChunker.Cut(score, 1, [0, 1]);

        Assert.Equal(4, score.MasterBars.Count);
        Assert.Equal(guitarBefore, NoteTimes(score).Where(note => note.Pitch > 36).ToList());
        foreach (var bar in score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars))
        {
            Assert.Equal(bar.MasterBar.CalculateDuration(), bar.Voices[0].Beats.Sum(beat => beat.PlaybackDuration));
        }
    }

    [Fact]
    public void Cut_NotesOfOtherTracksDoNotStopACut()
    {
        // Track 1 holds a whole note, but only track 0 is written, so the bar is still cut.
        var score = TestSongs.FromAlphaTex("\\track \"G\" :4 0.6 2.6 3.6 5.6 | \\track \"Pad\" \\instrument 89 :1 C4 |");

        var song = BeatChunker.Cut(score, 2, [0]);

        Assert.Equal(2, score.MasterBars.Count);
        Assert.Empty(song.Warnings);
    }

    [Fact]
    public void Cut_TripletsOfOtherTracksDoNotStopACut()
    {
        // Keys play quarter-note triplets across beat 3, but only the guitar is written.
        var score = TestSongs.FromAlphaTex(
            "\\track \"G\" :4 0.6 2.6 3.6 5.6 | \\track \"Keys\" \\instrument 0 :4 C4 C4 {tu 3} C4 {tu 3} C4 {tu 3} C4 |");

        var song = BeatChunker.Cut(score, 2, [0]);

        Assert.Equal(2, score.MasterBars.Count);
        Assert.Empty(song.Warnings);
        Assert.Equal("", OutputValidatorCheck(score));
    }

    private static string OutputValidatorCheck(Score score) =>
        GuitarProWizard.Core.Validation.OutputValidator.CheckGuitarPro(
            GuitarProWriter.ToBytes(score), new GuitarProWizard.Core.Validation.ExpectedContent(2, 2, 4));

    [Fact]
    public void Cut_SongStillSavesAndReloads()
    {
        var score = TestSongs.FromAlphaTex("\\track \"G\" \\ts 7 8 :8 0.6 2.6 3.6 5.6 7.6 8.6 10.6 |");

        // 7/8 is 3.5 beats: 1 + 1 + 1.5 (the half beat left over joins the last piece).
        var song = BeatChunker.Cut(score, 1, [0]);
        var reloaded = ScoreReader.Load(GuitarProWriter.ToBytes(score));

        Assert.Equal(["beat 1", "beat 2", "beats 3-4"], song.Chunks.Select(chunk => chunk.Label));
        Assert.Equal([2.0, 2.0, 3.0], reloaded.MasterBars.Select(masterBar => masterBar.TimeSignatureNumerator));
        Assert.Equal(7, reloaded.Tracks[0].Staves[0].Bars.Sum(ScoreFacts.CountNotes));
    }

    [Fact]
    public void RemoveBrokenTempos_DropsATempoOfZero()
    {
        var score = TestSongs.FromBarFrets(0, 2);
        score.MasterBars[1].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 0 });

        var warnings = TempoFixer.RemoveBrokenTempos(score);

        Assert.Equal("Bar 2: a tempo of 0 BPM was ignored.", Assert.Single(warnings));
        Assert.Empty(score.MasterBars[1].TempoAutomations);
    }

    // The frets of each bar of the first track, one list per bar.
    private static List<List<int>> FretsPerBar(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.Select(bar => bar.Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (int)note.Fret).ToList())];

    [Fact]
    public void Cut_AOneBarRepeatSign_GivesEveryPieceTheNotesOfTheBarItRepeats()
    {
        var score = PercentBarSongs.Marked(TestSongs.FromAlphaTex("\\track \"G\" :4 1.6 2.6 3.6 4.6 | r | 5.6 6.6 7.6 8.6 |"), [1]);

        BeatChunker.Cut(score, 2, [0]);

        Assert.Equal([[1, 2], [3, 4], [1, 2], [3, 4], [5, 6], [7, 8]], FretsPerBar(score));
        Assert.All(score.Tracks[0].Staves[0].Bars, bar => Assert.Equal(SimileMark.None, bar.SimileMark));
    }

    [Fact]
    public void Cut_ATwoBarRepeatSign_GivesEveryPieceTheNotesOfTheBarItRepeats()
    {
        var score = PercentBarSongs.Marked(TestSongs.FromAlphaTex("\\track \"G\" :4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 | r | r |"), [2, 3]);

        BeatChunker.Cut(score, 2, [0]);

        Assert.Equal([[1, 2], [3, 4], [5, 6], [7, 8], [1, 2], [3, 4], [5, 6], [7, 8]], FretsPerBar(score));
    }

    [Theory]
    [InlineData(":16 1.6{tu 7} 1.6{tu 7} 1.6{tu 7} 1.6{tu 7} 1.6{tu 7} 1.6{tu 7} 1.6{tu 7} :4 2.6 3.6 4.6")]
    [InlineData(":8 1.6{tu 7} :16 1.6{tu 7} 1.6{tu 7} 1.6{tu 7} 1.6{tu 7} 1.6{tu 7} :4 2.6 3.6 4.6")]
    [InlineData(":32 1.6{tu 9} 1.6{tu 9} 1.6{tu 9} 1.6{tu 9} 1.6{tu 9} 1.6{tu 9} 1.6{tu 9} 1.6{tu 9} 1.6{tu 9} :4 2.6 3.6 4.6")]
    public void Cut_AfterAnUnevenTupletGroup_CutsOnEveryBeat(string bar)
    {
        var score = TestSongs.FromAlphaTex("\\track \"G\" " + bar + " |");

        var song = BeatChunker.Cut(score, 1, [0]);

        Assert.Equal(4, score.MasterBars.Count);
        Assert.Empty(song.Warnings);
    }

    [Fact]
    public void Cut_ASeptupletOfDrumHits_CutsOnEveryBeat()
    {
        var score = TestSongs.FromAlphaTex(
            "\\track \"D\" \\instrument percussion :16 36{tu 7} 36{tu 7} 36{tu 7} 36{tu 7} 36{tu 7} 36{tu 7} 36{tu 7} :4 38 38 38 |");

        var song = BeatChunker.Cut(score, 1, [0]);

        Assert.Equal(4, score.MasterBars.Count);
        Assert.Empty(song.Warnings);
    }

    [Fact]
    public void Cut_AHeldNoteAfterASeptuplet_IsStillNotCut()
    {
        var score = TestSongs.FromAlphaTex(
            "\\track \"G\" :16 1.6{tu 7} 1.6{tu 7} 1.6{tu 7} 1.6{tu 7} 1.6{tu 7} 1.6{tu 7} 1.6{tu 7} :2 2.6 :4 3.6 |");

        var song = BeatChunker.Cut(score, 1, [0]);

        Assert.Equal(3, score.MasterBars.Count);
        Assert.Contains("1 cut was left out", Assert.Single(song.Warnings));
    }

    [Theory]
    [InlineData("\\track \"G\" :4 1.6 5.5{gr h} 7.5 2.6 3.6 |")]
    [InlineData("\\track \"G\" :4 1.6 5.5{gr ss} 7.5 2.6 3.6 |")]
    public void Cut_AGraceNoteSlurredIntoItsBeat_IsCutBeforeWithItsMainNote(string bar)
    {
        var score = TestSongs.FromAlphaTex(bar);

        var song = BeatChunker.Cut(score, 1, [0]);

        Assert.Equal(4, score.MasterBars.Count);
        Assert.Empty(song.Warnings);
        Assert.Equal(2, score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats.Count);
    }

    [Theory]
    [InlineData("\\track \"G\" :4 5.5{ss} 7.5{gr} 9.5 2.6 3.6 |", 3, "1 cut was")] // into the grace note of beat 2
    [InlineData("\\track \"G\" :4 1.6 5.5{h} 7.5 2.6 |", 3, "1 cut was")] // from beat 2 to beat 3 without a grace note
    [InlineData("\\track \"G\" :4 5.5{h} 3.4 7.5 2.6 |", 2, "2 cuts")] // over beat 2
    public void Cut_ASlurFromBeforeTheCut_StopsIt(string bar, int bars, string leftOut)
    {
        var score = TestSongs.FromAlphaTex(bar);

        var song = BeatChunker.Cut(score, 1, [0]);

        Assert.Equal(bars, score.MasterBars.Count);
        Assert.StartsWith(leftOut, Assert.Single(song.Warnings), StringComparison.Ordinal);
    }
}
