using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Duplicates;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Splitting;
using static GuitarProWizard.Tests.Duplicates.DuplicateTestHelpers;

namespace GuitarProWizard.Tests.Duplicates;

// One collection: alphaTab's first settings load is not safe to run on several threads at once.
[Collection("Duplicates")]
public class DuplicateRemoverTests
{
    // A A A B B C C, one bar each.
    private static readonly int[] RepeatedFrets = [0, 0, 0, 2, 2, 5, 5];
    private static readonly int[] AllSevenBars = [0, 1, 2, 3, 4, 5, 6];

    [Fact]
    public void RemoveRepeats_KeepsFirstCopies()
    {
        var match = Settings(1, 4);
        var analysis = Analysis(TestSongs.FromBarFrets(RepeatedFrets), match);

        var result = DuplicateRemover.RemoveRepeats(AllSevenBars, analysis, match, new DuplicateSettings());

        Assert.Equal([0, 3, 5], result.KeptBars);
        Assert.Equal(
            ["bars 2-3 left out (2 copies of P1)", "bar 5 left out (copy of P2)", "bar 7 left out (copy of P3)"],
            RemovedRepeat.DescribeMerged(result.Removed, bar => bar));
    }

    [Fact]
    public void RemoveRepeats_FiveCopiesOfOneBlock_GiveOneClause()
    {
        var match = Settings(1, 4);
        var analysis = Analysis(TestSongs.FromBarFrets(0, 0, 0, 0, 0, 0, 2), match);

        var result = DuplicateRemover.RemoveRepeats([0, 1, 2, 3, 4, 5, 6], analysis, match, new DuplicateSettings());

        Assert.Equal([0, 6], result.KeptBars);
        Assert.Equal(["bars 2-6 left out (5 copies of bar 1)"], RemovedRepeat.DescribeMerged(result.Removed, bar => bar));
    }

    [Fact]
    public void Summarize_CountsTheBarsAndTheRepeats()
    {
        var match = Settings(1, 4);
        var analysis = Analysis(TestSongs.FromBarFrets(0, 0, 0, 0, 0, 0, 2), match);
        var result = DuplicateRemover.RemoveRepeats([0, 1, 2, 3, 4, 5, 6], analysis, match, new DuplicateSettings());

        Assert.Equal("5 bars left out: 5 repeats of bar 1", RemovedRepeat.Summarize(result.Removed, bar => bar));
        Assert.Equal("1 bar left out: 1 repeat of bar 1", RemovedRepeat.Summarize(result.Removed.Take(1), bar => bar));
        Assert.Equal("", RemovedRepeat.Summarize([], bar => bar));
    }

    [Fact]
    public void Summarize_WriteOutRepeats_CountsEveryPlayedBarLeftOut()
    {
        // A block of bars 1-2 played three times: the working bars 3-8 all map back to song bars 1-2.
        var copies = new[]
        {
            new RemovedRepeat([2, 3], [0, 1], ""),
            new RemovedRepeat([4, 5], [0, 1], ""),
            new RemovedRepeat([6, 7], [0, 1], ""),
        };

        Assert.Equal("6 bars left out: 3 repeats of bars 1-2", RemovedRepeat.Summarize(copies, bar => bar % 2));
    }

    [Theory]
    [InlineData("")]
    [InlineData("P1")]
    public void DescribeMerged_AWrittenOutRepeat_IsKeptOnce(string patternId)
    {
        // A block of bars 1-2 played three times: the working bars 3-6 are the same bars of the song.
        var copies = new[] { new RemovedRepeat([2, 3], [0, 1], patternId), new RemovedRepeat([4, 5], [0, 1], patternId) };

        Assert.Equal(["bars 1-2 kept once (2 more passes left out)"], RemovedRepeat.DescribeMerged(copies, bar => bar % 2));
    }

    [Fact]
    public void DescribeMerged_ARepeatThatAlsoComesBackElsewhere_GivesBothClauses()
    {
        // Bars 1-2 written out twice (working bars 1-4), and their music again at song bars 9-10 (working bars 5-6).
        var copies = new[] { new RemovedRepeat([2, 3], [0, 1], "P1"), new RemovedRepeat([4, 5], [0, 1], "P1") };

        var clauses = RemovedRepeat.DescribeMerged(copies, bar => bar < 4 ? bar % 2 : bar + 4);

        Assert.Equal(["bars 1-2 kept once (1 more pass left out)", "bars 9-10 left out (copy of P1)"], clauses);
    }

    [Fact]
    public void Summarize_NamesEveryRepeatedBlock()
    {
        var match = Settings(1, 4);
        var analysis = Analysis(TestSongs.FromBarFrets(RepeatedFrets), match);
        var result = DuplicateRemover.RemoveRepeats(AllSevenBars, analysis, match, new DuplicateSettings());

        Assert.Equal(
            "4 bars left out: 2 repeats of bar 1, 1 repeat of bar 4, 1 repeat of bar 6",
            RemovedRepeat.Summarize(result.Removed, bar => bar));
    }

    [Fact]
    public void RemoveRepeats_NeverRemovesBarsAnotherRepeatKeeps()
    {
        // 0 2 3 | 0 2 | 5 2 5: "2 5" at bars 5-6 overlaps the removed "0 2" copy, so bars 7-8 must stay.
        var match = Settings(2, 4);
        var analysis = Analysis(TestSongs.FromBarFrets(0, 2, 3, 0, 2, 5, 2, 5), match);

        var result = DuplicateRemover.RemoveRepeats([0, 1, 2, 3, 4, 5, 6, 7], analysis, match, new DuplicateSettings());

        Assert.Equal([0, 1, 2, 5, 6, 7], result.KeptBars);
    }

    [Fact]
    public void RemoveRepeats_KeptFirstCopyMayBeInsideARepeatBlock()
    {
        // The first "0 2" sits inside the repeat block of bars 4-7; it is kept, so the later copy can still go.
        var match = Settings(2, 4);
        var analysis = Analysis(TestSongs.FromBarFrets(1, 3, 5, 0, 2, 7, 8, 0, 2), match, new RepeatBlock(2, 5));

        var result = DuplicateRemover.RemoveRepeats([0, 1, 2, 3, 4, 5, 6, 7, 8], analysis, match, new DuplicateSettings());

        Assert.Equal([0, 1, 2, 3, 4, 5, 6], result.KeptBars);
    }

    [Fact]
    public void RemoveRepeats_KeepsLastCopies()
    {
        var match = Settings(1, 4);
        var analysis = Analysis(TestSongs.FromBarFrets(RepeatedFrets), match);
        var duplicates = new DuplicateSettings { Keep = KeepWhichCopies.Last };

        var result = DuplicateRemover.RemoveRepeats(AllSevenBars, analysis, match, duplicates);

        Assert.Equal([2, 4, 6], result.KeptBars);
    }

    [Fact]
    public void RemoveRepeats_KeepsTwoCopies()
    {
        var match = Settings(1, 4);
        var analysis = Analysis(TestSongs.FromBarFrets(RepeatedFrets), match);
        var duplicates = new DuplicateSettings { CopiesToKeep = 2 };

        var result = DuplicateRemover.RemoveRepeats(AllSevenBars, analysis, match, duplicates);

        Assert.Equal([0, 1, 3, 4, 5, 6], result.KeptBars);
    }

    [Fact]
    public void RemoveRepeats_DescribesLongerBlocks()
    {
        var match = Settings(2, 4);
        var analysis = Analysis(TestSongs.FromBarFrets(0, 2, 5, 7, 0, 2, 5, 7, 9), match);

        var result = DuplicateRemover.RemoveRepeats([0, 1, 2, 3, 4, 5, 6, 7, 8], analysis, match, new DuplicateSettings());

        Assert.Equal([0, 1, 2, 3, 8], result.KeptBars);
        Assert.Equal(["bars 5-8 left out (copy of P1)"], RemovedRepeat.DescribeMerged(result.Removed, bar => bar));
    }

    [Fact]
    public void RemoveRepeats_RemovesRepeatBlockOnlyAsWhole()
    {
        // A B A B where bars 3-4 are a repeat block: a 1-bar copy would cut it, a 2-bar copy takes all of it.
        var score = TestSongs.FromBarFrets(0, 2, 0, 2);
        var repeatBlock = new RepeatBlock(2, 3);
        var oneBar = Settings(1, 1);
        var upToTwoBars = Settings(1, 2);

        var cutResult = DuplicateRemover.RemoveRepeats(
            [0, 1, 2, 3], Analysis(score, oneBar, repeatBlock), oneBar, new DuplicateSettings());
        var wholeResult = DuplicateRemover.RemoveRepeats(
            [0, 1, 2, 3], Analysis(score, upToTwoBars, repeatBlock), upToTwoBars, new DuplicateSettings());

        Assert.Equal([0, 1, 2, 3], cutResult.KeptBars);
        Assert.Equal([0, 1], wholeResult.KeptBars);
    }

    [Fact]
    public void RemoveRepeats_WorksOnBarListWithGaps()
    {
        var match = Settings(1, 4);
        var analysis = Analysis(TestSongs.FromBarFrets(RepeatedFrets), match);

        var result = DuplicateRemover.RemoveRepeats([0, 2, 3, 6], analysis, match, new DuplicateSettings());

        Assert.Equal([0, 3, 6], result.KeptBars);
    }

    [Fact]
    public void RemoveAfterSplitting_RemovesInsidePartsAndMarksSameParts()
    {
        var match = Settings(1, 4);
        var analysis = Analysis(TestSongs.FromBarFrets(0, 0, 2, 5, 7, 5, 7), match);
        var parts = new List<PartPlan>
        {
            new() { PartNumber = 1, Bars = [0, 1, 2] },
            new() { PartNumber = 2, Bars = [3, 4] },
            new() { PartNumber = 3, Bars = [5, 6] },
        };

        DuplicateRemover.RemoveAfterSplitting(parts, analysis, match, new DuplicateSettings());

        Assert.Equal([0, 2], parts[0].Bars);
        Assert.Single(parts[0].RemovedDuplicates);
        Assert.False(parts[0].IsDropped);
        Assert.False(parts[1].IsDropped);
        Assert.Equal("Part 2", parts[2].SameAs);
    }

    [Fact]
    public void NumberWrittenParts_NumbersOnlyThePartsThatStayAndPointsToTheirNewNumbers()
    {
        var parts = new List<PartPlan>
        {
            new() { PartNumber = 1 },
            new() { PartNumber = 2, SameAs = "Part 1" },
            new() { PartNumber = 3 },
            new() { PartNumber = 4, SameAs = "Part 3" },
            new() { PartNumber = 5 },
        };

        DuplicateRemover.NumberWrittenParts(parts);

        Assert.Equal([1, 0, 2, 0, 3], parts.Select(part => part.PartNumber));
        Assert.Equal(["", "Part 1", "", "Part 2", ""], parts.Select(part => part.SameAs));
    }

    [Fact]
    public void RemoveRepeats_LargeSongIsFast()
    {
        const int barCount = 320;
        // Wide: only against work that has become far slower, never against a busy PC.
        const int maximumSeconds = 30;
        var bars = Enumerable.Range(0, barCount)
            .Select(bar => QuarterBar(bar % 7 == 0 ? 20 + bar % 90 : 40 + bar % 12))
            .ToArray();
        var music = Song(Enumerable.Range(0, 10).Select(track => Track(track, false, bars)).ToArray());
        var match = new MatchSettings();
        var analysis = new SongAnalysis
        {
            Bars = [],
            AnalysisMusic = music,
            Comparer = new PatternMatcher(music, match),
        };
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        var result = DuplicateRemover.RemoveRepeats(
            Enumerable.Range(0, barCount).ToArray(), analysis, match, new DuplicateSettings());

        Assert.True(result.KeptBars.Count < barCount);
        Assert.True(stopwatch.Elapsed.TotalSeconds < maximumSeconds, $"took {stopwatch.Elapsed.TotalSeconds:F1} s");
    }

    [Fact]
    public void RemoveAfterSplitting_KeepLastMarksEarlierPart()
    {
        var match = Settings(1, 4);
        var analysis = Analysis(TestSongs.FromBarFrets(5, 7, 5, 7), match);
        var parts = new List<PartPlan>
        {
            new() { PartNumber = 1, Bars = [0, 1] },
            new() { PartNumber = 2, Bars = [2, 3] },
        };

        DuplicateRemover.RemoveAfterSplitting(parts, analysis, match, new DuplicateSettings { Keep = KeepWhichCopies.Last });

        Assert.Equal("Part 2", parts[0].SameAs);
        Assert.False(parts[1].IsDropped);
    }

    [Theory]
    [InlineData(KeepWhichCopies.First, "0 1 2 3 8")]
    [InlineData(KeepWhichCopies.Last, "0 4 8 9 10 11")]
    public void RemoveRepeats_TheCopyThatStaysServesAsTheEarlierCopyAgain(KeepWhichCopies keep, string keptBars)
    {
        // Bars 1-4 come back once whole and later only as bars 2-4.
        var match = Settings(2, 4);
        var analysis = Analysis(TestSongs.FromBarFrets(1, 2, 3, 4, 1, 2, 3, 4, 5, 2, 3, 4), match);
        var duplicates = new DuplicateSettings { Keep = keep };

        var result = DuplicateRemover.RemoveRepeats(Enumerable.Range(0, 12).ToList(), analysis, match, duplicates);

        Assert.Equal(keptBars, string.Join(" ", result.KeptBars));
    }

    [Theory]
    [InlineData("1 2 3 4 5 1 2 3 4 6", "0 1 2 3 4 9")]
    [InlineData("5 1 2 3 4 6 1 2 3 4", "0 1 2 3 4 5")]
    public void RemoveRepeats_BelowFullSimilarity_ABarWithOtherMusicIsNotCarriedAlong(string frets, string keptBars)
    {
        var match = Settings(1, 8);
        match.SimilarityPercent = 75;
        var analysis = Analysis(TestSongs.FromBarFrets(frets.Split(' ').Select(int.Parse).ToArray()), match);

        var result = DuplicateRemover.RemoveRepeats(Enumerable.Range(0, 10).ToList(), analysis, match, new DuplicateSettings());

        Assert.Equal(keptBars, string.Join(" ", result.KeptBars));
    }

    [Fact]
    public void RemoveAfterSplitting_BelowFullSimilarity_PartsThatDifferInOneWholeBarAreBothWritten()
    {
        var match = Settings(1, 4);
        match.SimilarityPercent = 75;
        var analysis = Analysis(TestSongs.FromBarFrets(1, 2, 3, 4, 1, 2, 3, 9), match);
        PartPlan[] parts = [new PartPlan { PartNumber = 1, Bars = [0, 1, 2, 3] }, new PartPlan { PartNumber = 2, Bars = [4, 5, 6, 7] }];

        DuplicateRemover.RemoveAfterSplitting(parts, analysis, match, new DuplicateSettings(), insideParts: false);

        Assert.Equal("", parts[1].SameAs);
    }

    // Every N beats: two pieces for each bar, so piece 0 and 1 are bar 1.
    private static readonly string[] HalfBars =
        ["beats 1-2", "beats 3-4", "beats 1-2", "beats 3-4", "beats 1-2", "beats 3-4", "beats 1-2", "beats 3-4"];

    private static void AssertNamedInPieces(string notes, string details, string[] labels, params RemovedRepeat[] copies)
    {
        // The first label comes once in each bar.
        int piecesInABar = labels.Length / labels.Count(label => label == labels[0]);

        Assert.Equal(notes, RemovedRepeat.Summarize(copies, piece => piece / piecesInABar, labels));
        Assert.Equal(details, string.Join("; ", RemovedRepeat.DescribeMerged(copies, piece => piece / piecesInABar, labels)));
    }

    [Fact]
    public void Pieces_AWholeBarInTwoPiecesIsOneBar()
    {
        AssertNamedInPieces("2 pieces left out: 1 repeat of bar 1", "bar 2 left out (copy of bar 1)",
            HalfBars, new RemovedRepeat([2, 3], [0, 1], ""));
    }

    [Fact]
    public void Pieces_AWholeBarInFourPiecesIsOneBar()
    {
        string[] beats = ["beat 1", "beat 2", "beat 3", "beat 4", "beat 1", "beat 2", "beat 3", "beat 4"];

        AssertNamedInPieces("4 pieces left out: 1 repeat of bar 1", "bar 2 left out (copy of bar 1)",
            beats, new RemovedRepeat([4, 5, 6, 7], [0, 1, 2, 3], ""));
    }

    [Fact]
    public void Pieces_HalfABarIsNamedWithItsBeats()
    {
        AssertNamedInPieces("1 piece left out: 1 repeat of bar 1 (beats 1-2)", "bar 2 (beats 1-2) left out (copy of bar 1 (beats 1-2))",
            HalfBars, new RemovedRepeat([2], [0], ""));
    }

    [Fact]
    public void Pieces_ABlockAcrossABarLineIsNamedByItsFirstAndLastPlace()
    {
        AssertNamedInPieces(
            "2 pieces left out: 1 repeat of bar 1 (beats 3-4) to bar 2 (beats 1-2)",
            "bar 3 (beats 3-4) to bar 4 (beats 1-2) left out (copy of bar 1 (beats 3-4) to bar 2 (beats 1-2))",
            HalfBars, new RemovedRepeat([5, 6], [1, 2], ""));
    }

    [Fact]
    public void Pieces_TwoHalvesOfOneBarAreTwoBlocks()
    {
        AssertNamedInPieces(
            "2 pieces left out: 1 repeat of bar 1 (beats 1-2), 1 repeat of bar 1 (beats 3-4)",
            "bar 2 (beats 1-2) left out (copy of bar 1 (beats 1-2)); bar 2 (beats 3-4) left out (copy of bar 1 (beats 3-4))",
            HalfBars, new RemovedRepeat([2], [0], ""), new RemovedRepeat([3], [1], ""));
    }

    // One bar each: A = E2 G2 A2 B2, B = A with another first note, C = A with another second note.
    private const string RiffA = "0.6 3.6 5.6 7.6";
    private const string RiffB = "1.6 3.6 5.6 7.6";
    private const string RiffC = "0.6 4.6 5.6 7.6";

    /// <summary>Each letter of <paramref name="riffs"/> is one bar and one part; at 75% A is like B and like C, B is not like C.</summary>
    private static string SameAsOfParts(string riffs, KeepWhichCopies keep, int copiesToKeep = 1, int similarity = 75)
    {
        var bars = riffs.Select(riff => riff == 'A' ? RiffA : riff == 'B' ? RiffB : RiffC);
        var match = Settings(1, 1);
        match.SimilarityPercent = similarity;
        var analysis = Analysis(TestSongs.FromAlphaTex("\\title \"T\" . :4 " + string.Join(" | ", bars) + " |"), match);
        var parts = Enumerable.Range(0, riffs.Length).Select(bar => new PartPlan { PartNumber = bar + 1, Bars = [bar] }).ToList();
        var duplicates = new DuplicateSettings { Keep = keep, CopiesToKeep = copiesToKeep };

        DuplicateRemover.RemoveAfterSplitting(parts, analysis, match, duplicates, insideParts: false);

        return string.Join(",", parts.Select(part => part.SameAs.Replace("Part ", "")));
    }

    [Theory]
    [InlineData("ABC", 1, "3,,")]
    [InlineData("ABBC", 1, "4,3,,")]
    [InlineData("ABBBC", 2, ",3,,,")]
    public void RemoveAfterSplitting_KeepLastBelowFullSimilarity_LeavesOutOnlyPartsLikeTheOneThatStays(string riffs, int copiesToKeep, string sameAs)
    {
        Assert.Equal(sameAs, SameAsOfParts(riffs, KeepWhichCopies.Last, copiesToKeep));
    }

    [Theory]
    [InlineData(KeepWhichCopies.First, 75, ",1,1")]
    [InlineData(KeepWhichCopies.Last, 100, ",,")]
    public void RemoveAfterSplitting_KeepFirstAndFullSimilarity_StayAsTheyWere(KeepWhichCopies keep, int similarity, string sameAs)
    {
        Assert.Equal(sameAs, SameAsOfParts("ABC", keep, similarity: similarity));
    }

    [Theory]
    [InlineData("ABC", "1 2")]
    [InlineData("ABBC", "2 3")]
    public void RemoveRepeats_KeepLastBelowFullSimilarity_LeavesOutOnlyBarsLikeTheOneThatStays(string riffs, string keptBars)
    {
        var bars = riffs.Select(riff => riff == 'A' ? RiffA : riff == 'B' ? RiffB : RiffC);
        var match = Settings(1, 1);
        match.SimilarityPercent = 75;
        var analysis = Analysis(TestSongs.FromAlphaTex("\\title \"T\" . :4 " + string.Join(" | ", bars) + " |"), match);

        var result = DuplicateRemover.RemoveRepeats(
            Enumerable.Range(0, riffs.Length).ToList(), analysis, match, new DuplicateSettings { Keep = KeepWhichCopies.Last });

        Assert.Equal(keptBars, string.Join(" ", result.KeptBars));
    }
}
