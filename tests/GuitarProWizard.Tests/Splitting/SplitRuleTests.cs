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
        Assert.Equal("Intro", result.Parts[0].SectionName);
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
        var settings = EveryN(20);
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
        var settings = EveryN(20);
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
        var settings = EveryN(20);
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
        var settings = EveryN(20);
        settings.MaximumBarsPerPart = 3;

        var result = Split(Analysis(7), settings);

        // 3, 3, 1 would leave a piece shorter than the minimum of 2.
        Assert.Equal([3, 2, 2], PartSizes(result));
        Assert.Equal(BoundaryReason.Maximum, result.Parts[1].StartReason);
    }

    [Fact]
    public void Maximum_NoBoundary_KeepsTheMinimumWhenItCan()
    {
        var settings = EveryN(20);
        settings.MinimumBarsPerPart = 6;
        settings.MaximumBarsPerPart = 8;

        var result = Split(Analysis(13), settings);

        Assert.Equal([7, 6], PartSizes(result));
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
    public void Snap_NeverMakesAPartLongerThanTheMaximum()
    {
        var analysis = Analysis(64);
        analysis.Sections = [new Section(0, 33, "A", BoundaryReason.Marker), new Section(34, 63, "B", BoundaryReason.Marker)];
        var settings = EveryN(32);
        settings.MaximumBarsPerPart = 32;
        settings.SnapWithinBars = 2;

        var result = Split(analysis, settings);

        Assert.Equal([32, 32], PartSizes(result));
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
    public void Snap_EveryN_MovesCutToNearbySection()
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

        Assert.Equal([5, 3, 4], PartSizes(result));
        Assert.Equal([BoundaryReason.SongStart, BoundaryReason.Marker, BoundaryReason.EveryN], StartReasons(result));
    }

    [Fact]
    public void Snap_Off_KeepsExactCuts()
    {
        var analysis = Analysis(12);
        analysis.Sections =
        [
            new Section(0, 4, "Intro", BoundaryReason.Marker),
            new Section(5, 11, "Verse", BoundaryReason.Marker),
        ];

        var result = Split(analysis, EveryN(4));

        Assert.Equal([4, 4, 4], PartSizes(result));
    }

    [Fact]
    public void Snap_EqualParts_MovesCutToNearbyRepeat()
    {
        var analysis = Analysis(12);
        analysis.RepeatBlocks = [new RepeatBlock(7, 11, 2)];
        var settings = Settings(SplitMethod.EqualParts);
        settings.NumberOfParts = 2;
        settings.SnapWithinBars = 2;

        var result = Split(analysis, settings);

        Assert.Equal([7, 5], PartSizes(result));
        Assert.Equal(BoundaryReason.Repeat, result.Parts[1].StartReason);
    }
}
