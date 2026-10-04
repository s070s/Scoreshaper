using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Splitting;
using GuitarProWizard.Core.Validation;
using static GuitarProWizard.Tests.Splitting.SplitTestData;

namespace GuitarProWizard.Tests.Splitting;

public class SplitMethodTests
{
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
    public void EqualParts_NearEqualBarCounts()
    {
        var settings = Settings(SplitMethod.EqualParts);
        settings.NumberOfParts = 3;

        var result = Split(Analysis(10), settings);

        Assert.Equal([3, 4, 3], PartSizes(result));
        Assert.Equal(BoundaryReason.EqualParts, result.Parts[1].StartReason);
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
}
