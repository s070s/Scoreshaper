using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Splitting;
using static GuitarProWizard.Tests.Splitting.SplitTestData;

namespace GuitarProWizard.Tests.Splitting;

/// <summary>A short part is never joined across bars that "At empty bars" left out.</summary>
public class SilentGapTests
{
    private static List<int> PartSizesOf(SongAnalysis analysis, SplitSettings settings) =>
        Splitter.Split(analysis, AllBars(analysis.BarCount), settings).Parts.Select(part => part.Bars.Count).ToList();

    private static SplitSettings AtEmptyBars()
    {
        var settings = Settings(SplitMethod.ByEmptyBars);
        settings.EmptyBarsInRow = 2;
        settings.MinimumBarsPerPart = 4;
        settings.MaximumBarsPerPart = 32;
        return settings;
    }

    private static SongAnalysis SongWithSilence(int barCount, params int[] silentBars)
    {
        var analysis = Analysis(barCount);
        foreach (int bar in silentBars)
        {
            analysis.EmptyBars[bar] = true;
            analysis.EmptyInOutputTracks[bar] = true;
        }

        return analysis;
    }

    [Fact]
    public void APhraseBetweenTwoSilences_StaysAPartOfItsOwn()
    {
        var analysis = SongWithSilence(20, 10, 11, 13, 14);

        Assert.Equal([10, 1, 5], PartSizesOf(analysis, AtEmptyBars()));
    }

    [Fact]
    public void AShortFirstPartBeforeASilence_StaysAPartOfItsOwn()
    {
        var analysis = SongWithSilence(13, 2, 3);

        Assert.Equal([2, 9], PartSizesOf(analysis, AtEmptyBars()));
    }

    [Fact]
    public void ARepeatWithSilentBarsInIt_StaysOnePartOfItsLength()
    {
        var analysis = SongWithSilence(12, 5, 6);
        analysis.RepeatBlocks = [new RepeatBlock(0, 11, 2)];
        var settings = AtEmptyBars();
        settings.KeepRepeatBlocksWhole = true;

        Assert.Equal([12], PartSizesOf(analysis, settings));
    }
}
