using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Splitting;
using GuitarProWizard.Core.Validation;
using static GuitarProWizard.Tests.Splitting.SplitTestData;

namespace GuitarProWizard.Tests.Splitting;

public class SplitMethodTests
{
    private static SongAnalysis RepeatWithSilentBars(int barCount, RepeatBlock block, params int[] silentBars)
    {
        var analysis = Analysis(barCount);
        analysis.RepeatBlocks = [block];
        foreach (int bar in silentBars)
        {
            analysis.EmptyBars[bar] = true;
            analysis.EmptyInOutputTracks[bar] = true;
        }

        return analysis;
    }

    [Theory]
    [InlineData(true, 0, 8)]
    [InlineData(false, 1, 6)]
    public void TrimEmptyBars_ARepeatThatPlays_StaysWholeAtBothEnds(bool keepWhole, int firstBar, int barCount)
    {
        // Bars 1-4 and 5-8 are repeats; bar 1 and bar 8 are silent.
        var analysis = RepeatWithSilentBars(8, new RepeatBlock(0, 3, 2), 0, 7);
        analysis.RepeatBlocks.Add(new RepeatBlock(4, 7, 2));
        var settings = Settings(SplitMethod.WholeSong);
        settings.KeepRepeatBlocksWhole = keepWhole;

        var result = Split(analysis, settings);

        Assert.Equal(firstBar, result.Parts[0].Bars[0]);
        Assert.Equal(barCount, result.Parts[0].Bars.Count);
    }

    [Fact]
    public void TrimEmptyBars_ASilentRepeat_AndSilentBarsOutsideRepeats_AreStillTrimmed()
    {
        var analysis = RepeatWithSilentBars(6, new RepeatBlock(0, 1, 2), 0, 1, 2, 5);

        var result = Split(analysis, Settings(SplitMethod.WholeSong));

        Assert.Equal([3, 4], result.Parts[0].Bars);
    }

    [Theory]
    [InlineData(true, 1, 6)]
    [InlineData(false, 2, 4)]
    public void ByEmptyBars_SilentBarsInsideARepeat_DoNotCutIt(bool keepWhole, int parts, int barsWritten)
    {
        var analysis = RepeatWithSilentBars(6, new RepeatBlock(0, 5, 2), 2, 3);
        var settings = Settings(SplitMethod.ByEmptyBars);
        settings.EmptyBarsInRow = 2;
        settings.KeepRepeatBlocksWhole = keepWhole;

        var result = Split(analysis, settings);

        Assert.Equal(parts, result.Parts.Count);
        Assert.Equal(barsWritten, result.Parts.Sum(part => part.Bars.Count));
    }

    [Fact]
    public void ByEmptyBars_SilenceThatWasLeftOutAsARepeat_StillCuts()
    {
        var analysis = Analysis(12);
        foreach (int bar in new[] { 4, 5 })
        {
            analysis.EmptyBars[bar] = true;
            analysis.EmptyInOutputTracks[bar] = true;
        }

        var settings = Settings(SplitMethod.ByEmptyBars);
        settings.EmptyBarsInRow = 2;

        var result = Splitter.Split(analysis, [0, 1, 2, 3, 6, 7, 8, 9, 10, 11], settings);

        Assert.Equal(2, result.Parts.Count);
        Assert.Equal([0, 1, 2, 3], result.Parts[0].Bars);
        Assert.Equal([6, 7, 8, 9, 10, 11], result.Parts[1].Bars);
    }

    [Fact]
    public void ByEmptyBars_TwoSilentBarsThatAreApartInTheSong_DoNotCut()
    {
        var analysis = Analysis(6);
        foreach (int bar in new[] { 1, 3 })
        {
            analysis.EmptyBars[bar] = true;
            analysis.EmptyInOutputTracks[bar] = true;
        }

        var settings = Settings(SplitMethod.ByEmptyBars);
        settings.EmptyBarsInRow = 2;

        // Bar 3, with music, was left out as a repeat.
        var result = Splitter.Split(analysis, [0, 1, 3, 4, 5], settings);

        Assert.Equal([0, 1, 3, 4, 5], Assert.Single(result.Parts).Bars);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ByRepeats_ASongThatIsOneRepeatedBlock_HasNoNote(bool hasStartSign)
    {
        var bars = PlainBars(8);
        bars[0] = Bar(0, repeatStart: hasStartSign);
        bars[7] = Bar(7, repeatEnd: true);
        var analysis = Analysis(bars);
        analysis.RepeatBlocks = RepeatBlockFinder.Find(bars);

        var result = Split(analysis, Settings(SplitMethod.ByRepeats));

        Assert.Single(result.Parts);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void ByRepeats_ALongBlockThatIsCut_SaysOnlyThat()
    {
        var analysis = Analysis(70);
        analysis.RepeatBlocks = [new RepeatBlock(0, 69, 2)];
        var settings = Settings(SplitMethod.ByRepeats);
        settings.MaximumBarsPerPart = 32;

        var result = Split(analysis, settings);

        Assert.Equal(["Bars 1-70 (between repeat signs) were cut, because a part may have at most 32 bars."], result.Warnings);
    }

    [Fact]
    public void ByRepeats_AStartSignWithoutAnEnd_IsNamed()
    {
        var bars = PlainBars(8);
        bars[2] = Bar(2, repeatStart: true);
        var analysis = Analysis(bars);
        analysis.RepeatBlocks = RepeatBlockFinder.Find(bars);

        var result = Split(analysis, Settings(SplitMethod.ByRepeats));

        Assert.Equal(["The repeat start has no repeat end: the song stays in one part."], result.Warnings);
    }

    [Fact]
    public void TrimEmptyBars_ARepeatLongerThanAPart_GivesNoSilentPart()
    {
        var analysis = RepeatWithSilentBars(40, new RepeatBlock(0, 39, 2), [.. Enumerable.Range(0, 34)]);
        var settings = Settings(SplitMethod.ByRepeats);
        settings.MaximumBarsPerPart = 32;

        var result = Split(analysis, settings);

        Assert.Equal([34, 35, 36, 37, 38, 39], Assert.Single(result.Parts).Bars);
    }

    [Fact]
    public void WholeSong_IsOnePart_EvenWhenLongerThanMaximum()
    {
        var settings = Settings(SplitMethod.WholeSong);
        settings.MaximumBarsPerPart = 4;

        var result = Split(Analysis(10), settings);

        Assert.Equal([10], PartSizes(result));
        Assert.Equal(1, result.Parts[0].PartNumber);
        Assert.Equal(BoundaryReason.SongStart, result.Parts[0].StartReason);
    }

    [Fact]
    public void EveryNBars_CutsEveryN()
    {
        var settings = Settings(SplitMethod.EveryNBars);
        settings.BarsPerPart = 4;

        var result = Split(Analysis(10), settings);

        Assert.Equal([4, 4, 2], PartSizes(result));
        Assert.Equal([BoundaryReason.SongStart, BoundaryReason.EveryN, BoundaryReason.EveryN], StartReasons(result));
        Assert.Equal([1, 2, 3], result.Parts.Select(part => part.PartNumber));
    }

    [Fact]
    public void EveryNBars_InputWithGaps_KeepsSourceBarIndexes()
    {
        var settings = Settings(SplitMethod.EveryNBars);
        settings.BarsPerPart = 3;

        var result = Splitter.Split(Analysis(8), [0, 1, 2, 5, 6, 7], settings);

        Assert.Equal([0, 1, 2], result.Parts[0].Bars);
        Assert.Equal([5, 6, 7], result.Parts[1].Bars);
    }

    [Fact]
    public void BySections_OnePartPerSection_NamedAfterSection()
    {
        var analysis = Analysis(10);
        analysis.Sections =
        [
            new Section(0, 2, "Intro", BoundaryReason.Marker),
            new Section(3, 7, "Verse", BoundaryReason.Marker),
            new Section(8, 9, "Section A", BoundaryReason.Music),
        ];

        var result = Split(analysis, Settings(SplitMethod.BySections));

        Assert.Equal([3, 5, 2], PartSizes(result));
        Assert.Equal(["Intro", "Verse", "Section A"], result.Parts.Select(part => part.SectionName));
        Assert.Equal([BoundaryReason.SongStart, BoundaryReason.Marker, BoundaryReason.Music], StartReasons(result));
    }

    [Fact]
    public void ByRepeats_EachBlockAndEachGapIsAPart()
    {
        var analysis = Analysis(10);
        analysis.RepeatBlocks = [new RepeatBlock(2, 4, 2), new RepeatBlock(5, 6, 2)];

        var result = Split(analysis, Settings(SplitMethod.ByRepeats));

        Assert.Equal([2, 3, 2, 3], PartSizes(result));
        Assert.Equal(BoundaryReason.Repeat, result.Parts[1].StartReason);
        Assert.Equal([7, 8, 9], result.Parts[3].Bars);
    }

    [Fact]
    public void RepeatSignPreset_GivesEveryShortBlockItsOwnPart()
    {
        var analysis = Analysis(8);
        analysis.RepeatBlocks = [new RepeatBlock(0, 1, 2), new RepeatBlock(2, 3, 2), new RepeatBlock(4, 5, 2), new RepeatBlock(6, 7, 2)];

        var result = Split(analysis, BuiltInPresets.Create("Practice parts between repeat signs").Split);

        Assert.Equal([2, 2, 2, 2], PartSizes(result));
    }

    [Fact]
    public void EqualParts_NearEqualBarCounts()
    {
        var settings = Settings(SplitMethod.EqualParts);
        settings.NumberOfParts = 3;

        var result = Split(Analysis(10), settings);

        Assert.Equal([3, 4, 3], PartSizes(result));
        Assert.Equal(BoundaryReason.EqualParts, result.Parts[1].StartReason);
    }

    [Fact]
    public void EqualParts_LongSong_KeepsTheAskedPartsAndIgnoresTheLongestPart()
    {
        var settings = Settings(SplitMethod.EqualParts);
        settings.NumberOfParts = 4;
        settings.MaximumBarsPerPart = 32;

        var result = Split(Analysis(140), settings);

        Assert.Equal([35, 35, 35, 35], PartSizes(result));
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void EqualParts_MorePartsThanBars_OnePartPerBar()
    {
        var settings = Settings(SplitMethod.EqualParts);
        settings.NumberOfParts = 5;

        var result = Split(Analysis(3), settings);

        Assert.Equal([1, 1, 1], PartSizes(result));
    }

    [Fact]
    public void ByEmptyBars_LongRunCutsAndIsLeftOut_ShortRunStays()
    {
        var analysis = Analysis(12);
        foreach (int bar in new[] { 4, 5, 8 })
        {
            analysis.EmptyBars[bar] = true;
            analysis.EmptyInOutputTracks[bar] = true;
        }

        var settings = Settings(SplitMethod.ByEmptyBars);
        settings.EmptyBarsInRow = 2;
        settings.LeaveOutEmptyBars = false;

        var result = Split(analysis, settings);

        Assert.Equal([0, 1, 2, 3], result.Parts[0].Bars);
        Assert.Equal([6, 7, 8, 9, 10, 11], result.Parts[1].Bars);
        Assert.Equal(BoundaryReason.EmptyBars, result.Parts[1].StartReason);
    }

    [Fact]
    public void ByEmptyBars_KeepsBarsWhereOutputTracksStillPlay()
    {
        // The analysis tracks rest in bars 4-5, but an output track (say drums) plays there: cut, but keep the bars.
        var analysis = Analysis(8);
        analysis.EmptyBars[4] = true;
        analysis.EmptyBars[5] = true;
        var settings = Settings(SplitMethod.ByEmptyBars);
        settings.EmptyBarsInRow = 2;

        var result = Split(analysis, settings);

        Assert.Equal([0, 1, 2, 3], result.Parts[0].Bars);
        Assert.Equal([4, 5, 6, 7], result.Parts[1].Bars);
        Assert.Equal("", PlanChecker.Check(8, result.Parts, new HashSet<int>(), analysis.EmptyInOutputTracks));
    }

    [Fact]
    public void ByEmptyBars_StillCutsWhenEmptyBarsAreLeftOut()
    {
        var analysis = Analysis(12);
        foreach (int bar in new[] { 4, 5, 8 })
        {
            analysis.EmptyBars[bar] = true;
            analysis.EmptyInOutputTracks[bar] = true;
        }

        var settings = Settings(SplitMethod.ByEmptyBars);
        settings.EmptyBarsInRow = 2;

        var result = Split(analysis, settings);

        // The run of bars 4-5 cuts the song; the single empty bar 8 stays because it is in the middle.
        Assert.Equal([0, 1, 2, 3], result.Parts[0].Bars);
        Assert.Equal([6, 7, 8, 9, 10, 11], result.Parts[1].Bars);
    }

    [Fact]
    public void LeaveOutEmptyBars_OnlyAtTheStartAndEnd()
    {
        // Bars 0, 2 and 5 are empty in all output tracks; bar 4 only in the analysis tracks.
        var analysis = Analysis(6);
        analysis.EmptyInOutputTracks[0] = true;
        analysis.EmptyInOutputTracks[2] = true;
        analysis.EmptyInOutputTracks[5] = true;
        analysis.EmptyBars[4] = true;
        var settings = Settings(SplitMethod.WholeSong);

        var leftOut = Split(analysis, settings);
        settings.LeaveOutEmptyBars = false;
        var kept = Split(analysis, settings);

        Assert.Equal([1, 2, 3, 4], leftOut.Parts[0].Bars);
        Assert.Equal([0, 1, 2, 3, 4, 5], kept.Parts[0].Bars);
    }

    [Fact]
    public void NoBars_GivesNoPartsAndAWarning()
    {
        var result = Splitter.Split(Analysis(4), [], Settings(SplitMethod.EveryNBars));

        Assert.Empty(result.Parts);
        Assert.Single(result.Warnings);
    }

    [Fact]
    public void BarOutsideSong_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => Splitter.Split(Analysis(4), [0, 9], Settings(SplitMethod.WholeSong)));
    }

    [Fact]
    public void Parts_GetSectionNameAndPatternIdsInOrderOfAppearance()
    {
        var analysis = Analysis(8);
        analysis.Sections =
        [
            new Section(0, 5, "Intro", BoundaryReason.Marker),
            new Section(6, 7, "Verse", BoundaryReason.Marker),
        ];
        analysis.Patterns =
        [
            new PatternOccurrence("P1", 0, 2, -1, 0),
            new PatternOccurrence("P2", 2, 2, -1, 0),
            new PatternOccurrence("P1", 4, 2, -1, 0),
            new PatternOccurrence("P2", 7, 1, -1, 0),
            new PatternOccurrence("P3", 6, 1, -1, 0),
        ];
        var settings = Settings(SplitMethod.EveryNBars);
        settings.BarsPerPart = 3;

        var result = Split(analysis, settings);

        Assert.Equal(["Intro", "Intro", "Verse"], result.Parts.Select(part => part.SectionName));
        Assert.Equal(["P1", "P2"], result.Parts[0].PatternIds);
        Assert.Equal(["P1"], result.Parts[1].PatternIds);
        Assert.Equal(["P3", "P2"], result.Parts[2].PatternIds);
    }

    [Fact]
    public void OneBarParts_InsideALongerRepeat_AreNamedAfterIt()
    {
        var analysis = Analysis(10);
        analysis.Patterns = [new PatternOccurrence("P1", 0, 4, -1, 0), new PatternOccurrence("P1", 4, 4, -1, 0)];
        var settings = Settings(SplitMethod.EveryNBars);
        settings.BarsPerPart = 1;

        var result = Split(analysis, settings);

        Assert.Equal(["P1", "P1", "P1", "P1", "P1", "P1", "P1", "P1", "", ""],
            result.Parts.Select(part => string.Join(" ", part.PatternIds)));
    }

    [Theory]
    [InlineData(140, 32, 30, 37, new[] { 30, 40, 35, 35 })]
    [InlineData(40, 8, 8, 11, new[] { 8, 12, 10, 10 })]
    public void EqualParts_APartThatGrewToHoldARepeat_IsNotCutAgain(int bars, int longest, int repeatStart, int repeatEnd, int[] expected)
    {
        var analysis = Analysis(bars);
        analysis.RepeatBlocks = [new RepeatBlock(repeatStart, repeatEnd, 2)];
        var settings = Settings(SplitMethod.EqualParts);
        settings.NumberOfParts = 4;
        settings.MaximumBarsPerPart = longest;
        settings.MinimumBarsPerPart = 4;

        var result = Split(analysis, settings);

        Assert.Equal(expected, PartSizes(result));
    }

    [Theory]
    [InlineData(0, "Empty bars were found only at the start or end: the song stays in one part.", true)]
    [InlineData(6, "Empty bars were found only at the start or end: the song stays in one part.", true)]
    [InlineData(-1, "No stretch of 2 empty bars found: the song stays in one part.", false)]
    public void ByEmptyBars_EmptyBarsOnlyAtAnEdge_AreNotCalledNotFound(int firstEmptyBar, string note, bool isInformationOnly)
    {
        var analysis = Analysis(10);
        for (int bar = firstEmptyBar; firstEmptyBar >= 0 && bar < firstEmptyBar + 4; bar++)
        {
            analysis.EmptyBars[bar] = true;
            analysis.EmptyInOutputTracks[bar] = true;
        }

        var settings = Settings(SplitMethod.ByEmptyBars);
        settings.EmptyBarsInRow = 2;

        var result = Split(analysis, settings);

        Assert.Equal([note], result.Warnings);
        Assert.Equal(isInformationOnly, Core.Batch.InformationNote.Is(result.Warnings[0]));
    }

    private static readonly string[] SectionNames =
        ["Intro", "Verse", "Pre-chorus", "Chorus", "Bridge", "Interlude", "Solo", "Outro"];

    /// <summary>80 bars with a marked section every 10 bars, like the demo songs.</summary>
    private static SongAnalysis EightMarkedSections()
    {
        var analysis = Analysis(80);
        analysis.Sections = SectionNames
            .Select((name, index) => new Section(index * 10, index * 10 + 9, name, BoundaryReason.Marker))
            .ToList();
        return analysis;
    }

    [Fact]
    public void EveryFourBarsPreset_OnTenBarSections_GivesPartsOfExactlyFourBars()
    {
        var settings = BuiltInPresets.Create("Every 4 bars").Split;

        var result = Split(EightMarkedSections(), settings);

        Assert.Equal(Enumerable.Repeat(4, 20), PartSizes(result));
        Assert.Equal(80, result.Parts.Sum(part => part.Bars.Count));
    }

    [Fact]
    public void EqualParts_NearASectionStart_StaysEqual()
    {
        var analysis = Analysis(40);
        analysis.Sections =
        [
            new Section(0, 27, "Verse", BoundaryReason.Marker),
            new Section(28, 39, "Chorus", BoundaryReason.Marker),
        ];
        var settings = BuiltInPresets.Create("Equal parts").Split;
        settings.NumberOfParts = 4;

        var result = Split(analysis, settings);

        Assert.Equal([10, 10, 10, 10], PartSizes(result));
        Assert.Equal(40, result.Parts.Sum(part => part.Bars.Count));
    }

    [Fact]
    public void ByRepeats_NoRepeatSigns_SaysItCutByTheLimit()
    {
        var settings = Settings(SplitMethod.ByRepeats);
        settings.MaximumBarsPerPart = 32;

        var result = Split(Analysis(70), settings);

        Assert.Equal(["No repeat signs found: cut by the 32-bar limit."], result.Warnings);
        Assert.Equal(70, result.Parts.Sum(part => part.Bars.Count));
    }

    [Fact]
    public void ByRepeats_NoRepeatSignsInAShortSong_SaysItStaysInOnePart()
    {
        var result = Split(Analysis(10), Settings(SplitMethod.ByRepeats));

        Assert.Equal(["No repeat signs found: the song stays in one part."], result.Warnings);
    }

    [Fact]
    public void ByRepeats_WithRepeatSigns_HasNoNote()
    {
        var analysis = Analysis(10);
        analysis.RepeatBlocks = [new RepeatBlock(2, 4, 2)];

        var result = Split(analysis, Settings(SplitMethod.ByRepeats));

        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void ByEmptyBars_NoEmptyBars_SaysItCutByTheLimit()
    {
        var settings = Settings(SplitMethod.ByEmptyBars);
        settings.EmptyBarsInRow = 3;
        settings.MaximumBarsPerPart = 32;

        var result = Split(Analysis(40), settings);

        Assert.Equal(["No stretch of 3 empty bars found: cut by the 32-bar limit."], result.Warnings);
    }

    [Fact]
    public void ByEmptyBars_OneEmptyBarSet_TheNoteSpeaksOfOneBar()
    {
        var settings = Settings(SplitMethod.ByEmptyBars);
        settings.EmptyBarsInRow = 1;
        settings.MaximumBarsPerPart = 32;

        var result = Split(Analysis(40), settings);

        Assert.Equal(["No empty bar found: cut by the 32-bar limit."], result.Warnings);
    }

    [Fact]
    public void BySections_NoSections_SaysItCutByTheLimit()
    {
        var settings = Settings(SplitMethod.BySections);
        settings.MaximumBarsPerPart = 32;

        var result = Split(Analysis(40), settings);

        Assert.Equal(["No section changes found: cut by the 32-bar limit."], result.Warnings);
    }

    [Fact]
    public void EqualParts_SongTooShort_SaysFewerPartsWereMade()
    {
        var settings = Settings(SplitMethod.EqualParts);
        settings.NumberOfParts = 4;
        settings.MinimumBarsPerPart = 4;

        var result = Split(Analysis(6), settings);

        Assert.Equal(["This song is too short for 4 parts of at least 4 bars, so fewer parts were made."], result.Warnings);
        Assert.Equal(6, result.Parts.Sum(part => part.Bars.Count));
    }

    [Fact]
    public void EqualParts_EnoughBars_HasNoNote()
    {
        var settings = Settings(SplitMethod.EqualParts);
        settings.NumberOfParts = 4;

        var result = Split(Analysis(40), settings);

        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Parts_AreNamedAfterTheMarkersActiveInThem()
    {
        var settings = Settings(SplitMethod.EveryNBars);
        settings.BarsPerPart = 8;

        var result = Split(EightMarkedSections(), settings);

        // Bars 9-16 hold the end of "Intro" and the start of "Verse": the name is never taken from the first bar alone.
        Assert.Equal(
            ["Intro", "Intro + Verse", "Verse + Pre-chorus", "Pre-chorus + Chorus"],
            result.Parts.Take(4).Select(part => part.SectionName));
        Assert.Equal("Outro", result.Parts[^1].SectionName);
    }

    [Fact]
    public void Parts_ThatCrossManySections_ListTheFirstTwoAndCountTheRest()
    {
        var settings = Settings(SplitMethod.EveryNBars);
        settings.BarsPerPart = 25;

        var result = Split(EightMarkedSections(), settings);

        Assert.Equal("Intro + Verse + 1 more", result.Parts[0].SectionName);
    }

    [Fact]
    public void Parts_WithoutMarkers_GetNoInventedSectionName()
    {
        var analysis = Analysis(8);
        analysis.Sections =
        [
            new Section(0, 3, "Section A", BoundaryReason.Music),
            new Section(4, 7, "Section B", BoundaryReason.Music),
        ];
        var settings = Settings(SplitMethod.EveryNBars);
        settings.BarsPerPart = 4;

        var result = Split(analysis, settings);

        Assert.Equal(["", ""], result.Parts.Select(part => part.SectionName));
    }

    private static AlphaTab.Model.Score PickupSong(int fullBars)
    {
        string firstBar = "\\ts 1 4 :4 3.6 |";
        string fullBar = " \\ts 4 4 :4 3.6 3.6 3.6 3.6 |";
        return TestSongs.FromAlphaTex("\\track \"G\" " + firstBar + string.Concat(Enumerable.Repeat(fullBar, fullBars)));
    }

    private static AlphaTab.Model.Score SongOfBars(params string[] signatures) =>
        TestSongs.FromAlphaTex("\\track \"G\" " + string.Join(" ", signatures.Select(signature => signature == "1 4" ? "\\ts 1 4 :4 3.6 |" : $"\\ts {signature} :4 3.6 3.6 3.6 |")));

    private static string[] Times(string signature, int count) => [.. Enumerable.Repeat(signature, count)];

    [Fact]
    public void APickup_StaysOneWhenOneLaterBarHasItsSignature()
    {
        var score = TestSongs.FromAlphaTex("\\track \"G\" \\ts 1 4 :4 3.6 |" + string.Concat(Enumerable.Repeat(" \\ts 4 4 :4 3.6 3.6 3.6 3.6 |", 10))
            + " \\ts 1 4 :4 3.6 |" + string.Concat(Enumerable.Repeat(" \\ts 4 4 :4 3.6 3.6 3.6 3.6 |", 10)));
        var settings = Settings(SplitMethod.EveryNBars);
        settings.BarsPerPart = 4;

        var result = Split(Analysis(BarInfoReader.Read(score)), settings);

        Assert.True(BarInfoReader.Read(score)[0].IsAnacrusis);
        Assert.Equal([5, 4, 4], PartSizes(result).Take(3));
    }

    [Fact]
    public void APickup_IsNoneWhenItsSignatureKeepsComingBack_AndOneNeverSeenAgainStays()
    {
        var often = SongOfBars(["1 4", .. Times("3 4", 4), "1 4", .. Times("3 4", 4), "1 4", "3 4"]);
        var changing = SongOfBars("1 4", "3 4", "3 4", "2 4", "3 4");
        var full = SongOfBars(Times("3 4", 8));

        Assert.False(BarInfoReader.Read(often)[0].IsAnacrusis);
        Assert.True(BarInfoReader.Read(changing)[0].IsAnacrusis);
        Assert.False(BarInfoReader.Read(full)[0].IsAnacrusis);
    }

    [Fact]
    public void EveryNBars_ShortFirstBar_IsCountedWithTheNextBar()
    {
        var score = PickupSong(16);
        var analysis = Analysis(BarInfoReader.Read(score));
        var settings = Settings(SplitMethod.EveryNBars);
        settings.BarsPerPart = 8;

        var result = Split(analysis, settings);

        // Bars 1-9 (pickup + 8) and 10-17.
        Assert.True(BarInfoReader.Read(score)[0].IsAnacrusis);
        Assert.Equal([9, 8], PartSizes(result));
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7, 8], result.Parts[0].Bars);
        Assert.Equal(9, result.Parts[1].Bars[0]);
        Assert.True(result.Parts[0].StartsWithPickup);
        Assert.False(result.Parts[1].StartsWithPickup);
    }

    [Fact]
    public void EveryFourBarsPreset_OnARepeatedRiff_StillGivesPartsOfExactlyFourBars()
    {
        var analysis = Analysis(40);
        analysis.RepeatBlocks = [new RepeatBlock(0, 7, 2)];

        var result = Split(analysis, BuiltInPresets.Create("Every 4 bars").Split);

        Assert.Equal(Enumerable.Repeat(4, 10), PartSizes(result));
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void EqualPartsPreset_OnARepeatedRiff_StillGivesEqualParts()
    {
        var analysis = Analysis(40);
        analysis.RepeatBlocks = [new RepeatBlock(0, 14, 2)];
        var settings = BuiltInPresets.Create("Equal parts").Split;
        settings.NumberOfParts = 4;

        var result = Split(analysis, settings);

        Assert.Equal([10, 10, 10, 10], PartSizes(result));
    }

    [Fact]
    public void EveryNBars_KeepRepeatsWholeMovesACut_SaysWhichBarsMovedIt()
    {
        var analysis = Analysis(40);
        analysis.RepeatBlocks = [new RepeatBlock(0, 7, 2)];
        var settings = Settings(SplitMethod.EveryNBars);
        settings.BarsPerPart = 4;
        settings.KeepRepeatBlocksWhole = true;

        var result = Split(analysis, settings);

        Assert.Equal(8, result.Parts[0].Bars.Count);
        Assert.Equal(["Bars 1-8 were kept together (between repeat signs), so the cut was moved."], result.Warnings);
    }

    [Fact]
    public void EveryNBars_RepeatBlockAcrossThreeParts_GetsOneNote()
    {
        var analysis = Analysis(40);
        analysis.RepeatBlocks = [new RepeatBlock(2, 9, 2)];
        var settings = Settings(SplitMethod.EveryNBars);
        settings.BarsPerPart = 4;
        settings.MinimumBarsPerPart = 4;
        settings.KeepRepeatBlocksWhole = true;

        var result = Split(analysis, settings);

        Assert.Equal(12, result.Parts[0].Bars.Count);
        Assert.Equal(["Bars 3-10 were kept together (between repeat signs), so the cut was moved."], result.Warnings);
    }

    [Fact]
    public void BarInfo_AlternatingTimeSignatures_HaveNoPickup()
    {
        string sevenEight = "\\ts 7 8 :8 3.5 3.5 3.5 3.5 3.5 3.5 3.5 | ";
        string fourFour = "\\ts 4 4 :4 3.5 3.5 3.5 3.5 | ";
        var score = TestSongs.FromAlphaTex("\\track \"G\" " + sevenEight + fourFour + sevenEight + fourFour);

        Assert.False(BarInfoReader.Read(score)[0].IsAnacrusis);
    }

    [Fact]
    public void BarInfo_FirstBarAsLongAsTheNext_IsNoPickup()
    {
        var score = TestSongs.FromAlphaTex("\\track \"G\" \\ts 4 4 :4 3.6 3.6 3.6 3.6 | :4 3.6 3.6 3.6 3.6 |");

        Assert.False(BarInfoReader.Read(score)[0].IsAnacrusis);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ByRepeats_ABlockLeftOutStillCuts(bool isTwoBlocks)
    {
        var analysis = Analysis(14);
        analysis.RepeatBlocks = isTwoBlocks ? [new RepeatBlock(4, 5, 2), new RepeatBlock(6, 7, 2)] : [new RepeatBlock(4, 7, 2)];

        var result = Splitter.Split(analysis, [0, 1, 2, 3, 8, 9, 10, 11, 12, 13], Settings(SplitMethod.ByRepeats));

        Assert.Equal([4, 6], PartSizes(result));
    }

    [Fact]
    public void ByRepeats_AHoleWithoutABlockInItMakesNoCut()
    {
        var result = Splitter.Split(Analysis(10), [0, 1, 4, 5, 6, 7, 8, 9], Settings(SplitMethod.ByRepeats));

        Assert.Equal([8], PartSizes(result));
    }
}
