using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Settings;
using static GuitarProWizard.Tests.Splitting.SplitTestData;

namespace GuitarProWizard.Tests.Splitting;

public class SplitRuleTests
{
    private static SplitSettings EveryN(int barsPerPart)
    {
        var settings = Settings(SplitMethod.EveryNBars);
        settings.BarsPerPart = barsPerPart;
        return settings;
    }

    /// <summary>One part of the whole song, so the minimum and maximum rules can be tested alone.</summary>
    private static SplitSettings OnePart()
    {
        // "By sections" on a song without sections; "Equal parts" never cuts below its own part length.
        return Settings(SplitMethod.BySections);
    }

    [Fact]
    public void Minimum_ShortLastPartStays_WhenAllowed()
    {
        var settings = EveryN(4);
        settings.MinimumBarsPerPart = 3;

        var result = Split(Analysis(10), settings);

        Assert.Equal([4, 4, 2], PartSizes(result));
    }

    [Fact]
    public void Minimum_ShortLastPartJoinsPrevious_WhenNotAllowed()
    {
        var settings = EveryN(4);
        settings.MinimumBarsPerPart = 3;
        settings.AllowShorterLastPart = false;

        var result = Split(Analysis(10), settings);

        Assert.Equal([4, 6], PartSizes(result));
    }

    [Fact]
    public void Minimum_ShortFirstPartJoinsNext()
    {
        var analysis = Analysis(10);
        analysis.Sections =
        [
            new Section(0, 1, "Intro", BoundaryReason.Marker),
            new Section(2, 7, "Verse", BoundaryReason.Marker),
            new Section(8, 9, "Outro", BoundaryReason.Marker),
        ];
        var settings = Settings(SplitMethod.BySections);
        settings.MinimumBarsPerPart = 3;

        var result = Split(analysis, settings);

        Assert.Equal([8, 2], PartSizes(result));
        Assert.Equal("Intro + Verse", result.Parts[0].SectionName);
        Assert.Equal(BoundaryReason.SongStart, result.Parts[0].StartReason);
    }

    [Fact]
    public void Minimum_ShortMiddlePartJoinsPrevious()
    {
        var analysis = Analysis(10);
        analysis.Sections =
        [
            new Section(0, 3, "Intro", BoundaryReason.Marker),
            new Section(4, 5, "Fill", BoundaryReason.Marker),
            new Section(6, 9, "Verse", BoundaryReason.Marker),
        ];
        var settings = Settings(SplitMethod.BySections);
        settings.MinimumBarsPerPart = 3;

        var result = Split(analysis, settings);

        Assert.Equal([6, 4], PartSizes(result));
    }

    [Fact]
    public void Maximum_CutsOnFourBarGrid_TakingTheLatest()
    {
        var settings = OnePart();
        settings.MaximumBarsPerPart = 8;
        settings.MinimumBarsPerPart = 2;

        var result = Split(Analysis(20), settings);

        Assert.Equal([8, 8, 4], PartSizes(result));
        Assert.Equal(BoundaryReason.EveryN, result.Parts[1].StartReason);
    }

    [Fact]
    public void Maximum_PrefersRepeatBoundaryOverGrid()
    {
        var analysis = Analysis(20);
        analysis.RepeatBlocks = [new RepeatBlock(0, 5, 2)];
        var settings = OnePart();
        settings.MaximumBarsPerPart = 8;

        var result = Split(analysis, settings);

        Assert.Equal([6, 8, 6], PartSizes(result));
        Assert.Equal(BoundaryReason.Repeat, result.Parts[1].StartReason);
    }

    [Fact]
    public void Maximum_PrefersSectionOverRepeat()
    {
        var analysis = Analysis(20);
        analysis.RepeatBlocks = [new RepeatBlock(0, 5, 2)];
        analysis.Sections =
        [
            new Section(0, 2, "Intro", BoundaryReason.Marker),
            new Section(3, 19, "Verse", BoundaryReason.Marker),
        ];
        var settings = OnePart();
        settings.MaximumBarsPerPart = 8;
        settings.KeepRepeatBlocksWhole = false;

        var result = Split(analysis, settings);

        Assert.Equal(3, result.Parts[1].Bars[0]);
        Assert.Equal(BoundaryReason.Marker, result.Parts[1].StartReason);
        Assert.Equal("Verse", result.Parts[1].SectionName);
    }

    [Fact]
    public void Maximum_NoBoundary_CutsIntoEvenPieces()
    {
        var settings = OnePart();
        settings.MaximumBarsPerPart = 3;

        var result = Split(Analysis(7), settings);

        // 3, 3, 1 would leave a piece shorter than the minimum of 2.
        Assert.Equal([3, 2, 2], PartSizes(result));
        Assert.Equal(BoundaryReason.Maximum, result.Parts[1].StartReason);
    }

    [Fact]
    public void Maximum_NoBoundary_KeepsTheMinimumWhenItCan()
    {
        var settings = OnePart();
        settings.MinimumBarsPerPart = 6;
        settings.MaximumBarsPerPart = 8;

        var result = Split(Analysis(13), settings);

        Assert.Equal([7, 6], PartSizes(result));
    }

    [Fact]
    public void FourBarGroups_AreCountedFromTheSectionThatStartsInsideThePart()
    {
        var analysis = Analysis(9);
        analysis.Sections =
        [
            new Section(0, 0, "Intro", BoundaryReason.Marker),
            new Section(1, 8, "Verse", BoundaryReason.Marker),
        ];
        var settings = Settings(SplitMethod.BySections);
        settings.MinimumBarsPerPart = 4;
        settings.MaximumBarsPerPart = 8;

        var result = Split(analysis, settings);

        Assert.Equal([5, 4], PartSizes(result));
    }

    [Fact]
    public void EveryNBars_CountsFromTheFirstFullBarAfterAPickup()
    {
        var bars = PlainBars(9);
        bars[0] = bars[0] with { IsAnacrusis = true };
        var settings = EveryN(4);
        settings.MinimumBarsPerPart = 1;

        var result = Split(Analysis(bars), settings);

        Assert.Equal([5, 4], PartSizes(result));
    }

    [Fact]
    public void EveryN_BelowTheShortestPart_StillMakesPartsOfN()
    {
        var settings = EveryN(2);
        settings.MinimumBarsPerPart = 4;

        var result = Split(Analysis(40), settings);

        Assert.Equal(Enumerable.Repeat(2, 20), PartSizes(result));
    }

    [Fact]
    public void EveryN_PickupPlusN_IsNotCutAtTheLongestPart()
    {
        var bars = PlainBars(65);
        bars[0] = bars[0] with { IsAnacrusis = true };
        var settings = EveryN(32);
        settings.MaximumBarsPerPart = 32;

        var result = Split(Analysis(bars), settings);

        Assert.Equal([33, 32], PartSizes(result));
    }

    [Fact]
    public void EveryN_MoreThanTheLongestPart_IsNotCut()
    {
        var settings = EveryN(40);
        settings.MaximumBarsPerPart = 32;

        var result = Split(Analysis(80), settings);

        Assert.Equal([40, 40], PartSizes(result));
    }

    [Fact]
    public void EveryN_BelowTheShortestPart_StillJoinsOddLeftoversShorterThanN()
    {
        var settings = EveryN(3);
        settings.MinimumBarsPerPart = 4;
        settings.AllowShorterLastPart = false;

        var result = Split(Analysis(10), settings);

        Assert.Equal([3, 3, 4], PartSizes(result));
    }

    [Fact]
    public void KeepRepeatBlocksWhole_MovesCutToBlockStart()
    {
        var analysis = Analysis(12);
        analysis.RepeatBlocks = [new RepeatBlock(2, 5, 2)];

        var result = Split(analysis, EveryN(4));

        Assert.Equal([0, 1], result.Parts[0].Bars);
        Assert.Equal([2, 3, 4, 5, 6, 7], result.Parts[1].Bars);
        Assert.Equal(BoundaryReason.Repeat, result.Parts[1].StartReason);
    }

    [Fact]
    public void KeepRepeatBlocksWhole_Off_CutsInsideBlock()
    {
        var analysis = Analysis(12);
        analysis.RepeatBlocks = [new RepeatBlock(2, 5, 2)];
        var settings = EveryN(4);
        settings.KeepRepeatBlocksWhole = false;

        var result = Split(analysis, settings);

        Assert.Equal([4, 4, 4], PartSizes(result));
    }

    [Fact]
    public void KeepRepeatBlocksWhole_BlockLongerThanMaximum_IsCutWithWarning()
    {
        var analysis = Analysis(12);
        analysis.RepeatBlocks = [new RepeatBlock(0, 9, 2)];
        var settings = EveryN(4);
        settings.MaximumBarsPerPart = 4;

        var result = Split(analysis, settings);

        Assert.Equal([4, 4, 4], PartSizes(result));
        Assert.Single(result.Warnings);
    }

    [Fact]
    public void KeepRepeatBlocksWhole_Warning_UsesPlainWordsAndTheRealLimit()
    {
        var analysis = Analysis(24);
        analysis.RepeatBlocks = [new RepeatBlock(0, 9, 2)];
        var settings = EveryN(6);
        settings.MaximumBarsPerPart = 4;

        var result = Split(analysis, settings);

        // Every 6 bars never cuts a part it just made, so the limit is 6 and not the Longest part setting of 4.
        Assert.Equal("Bars 1-10 (between repeat signs) were cut, because a part may have at most 6 bars.", Assert.Single(result.Warnings));
    }

    [Fact]
    public void KeepRepeatBlocksWhole_Warning_SaysOneBarForALimitOfOne()
    {
        var analysis = Analysis(4);
        analysis.RepeatBlocks = [new RepeatBlock(0, 1, 2)];
        var settings = EveryN(1);
        settings.MaximumBarsPerPart = 1;

        var result = Split(analysis, settings);

        Assert.Equal("Bars 1-2 (between repeat signs) were cut, because a part may have at most 1 bar.", Assert.Single(result.Warnings));
    }

    [Fact]
    public void EveryN_IgnoresTheOldSnapRange_CutsStayExactlyEveryN()
    {
        var analysis = Analysis(12);
        analysis.Sections =
        [
            new Section(0, 4, "Intro", BoundaryReason.Marker),
            new Section(5, 11, "Verse", BoundaryReason.Marker),
        ];
        var settings = EveryN(4);
        settings.SnapWithinBars = 2;

        var result = Split(analysis, settings);

        Assert.Equal([4, 4, 4], PartSizes(result));
        Assert.Equal([BoundaryReason.SongStart, BoundaryReason.EveryN, BoundaryReason.EveryN], StartReasons(result));
    }

    [Fact]
    public void EqualParts_IgnoresTheOldSnapRange_PartsStayEqual()
    {
        var analysis = Analysis(12);
        analysis.RepeatBlocks = [new RepeatBlock(7, 11, 2)];
        var settings = Settings(SplitMethod.EqualParts);
        settings.NumberOfParts = 2;
        settings.SnapWithinBars = 2;

        var result = Split(analysis, settings);

        Assert.Equal([6, 6], PartSizes(result));
        Assert.Equal(BoundaryReason.EqualParts, result.Parts[1].StartReason);
    }

    [Fact]
    public void KeepRepeatBlocksWhole_DoesNotCutInsideASecondEndingWithItsOwnSign()
    {
        var bars = PlainBars(12);
        bars[0] = Bar(0, repeatStart: true);
        bars[1] = Bar(1, repeatEnd: true, alternateEndings: 1);
        bars[2] = Bar(2, alternateEndings: 2);
        bars[4] = Bar(4, repeatEnd: true);
        bars[5] = Bar(5, alternateEndings: 4);
        var analysis = Analysis(bars);
        analysis.RepeatBlocks = Core.Analysis.RepeatBlockFinder.Find(bars);
        var settings = Settings(SplitMethod.EveryNBars);
        settings.BarsPerPart = 4;

        var result = Split(analysis, settings);

        Assert.DoesNotContain(result.Parts, part => part.Bars[0] is > 0 and <= 5);
    }

    [Theory]
    [InlineData(15, 4, 6, "4 6 5")]
    [InlineData(26, 8, 12, "8 8 10")]
    [InlineData(10, 4, 5, "5 5")]
    [InlineData(5, 4, 4, "4 1")]
    [InlineData(40, 4, 32, "32 8")]
    public void LongPart_TheGridLeavesNoCrumb(int bars, int shortest, int longest, string sizes)
    {
        var settings = OnePart();
        settings.MinimumBarsPerPart = shortest;
        settings.MaximumBarsPerPart = longest;

        var result = Split(Analysis(bars), settings);

        Assert.Equal(sizes, string.Join(' ', PartSizes(result)));
    }
}
