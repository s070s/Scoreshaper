using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Splitting;

namespace GuitarProWizard.Tests.Splitting;

/// <summary>Same music when every bar pair has the same music ID (lists of different length never match).</summary>
public sealed class FakeComparer : IMusicComparer
{
    private readonly int[] musicIdPerBar;

    public FakeComparer(int[] musicIdPerBar)
    {
        this.musicIdPerBar = musicIdPerBar;
    }

    public bool SameMusic(IReadOnlyList<int> barsA, IReadOnlyList<int> barsB)
    {
        if (barsA.Count != barsB.Count)
        {
            return false;
        }

        return barsA.Select(bar => musicIdPerBar[bar]).SequenceEqual(barsB.Select(bar => musicIdPerBar[bar]));
    }
}

/// <summary>Builds small song analyses by hand for splitting and section tests.</summary>
public static class SplitTestData
{
    public static BarInfo Bar(
        int index, string? marker = null, bool repeatStart = false, bool repeatEnd = false, int alternateEndings = 0) =>
        new(index, marker, repeatStart, repeatEnd, repeatEnd ? 2 : 0, alternateEndings, false, false, false, false, 120, false);

    public static List<BarInfo> PlainBars(int count) => Enumerable.Range(0, count).Select(index => Bar(index)).ToList();

    /// <summary>Analysis with no tracks; by default every bar holds different music.</summary>
    public static SongAnalysis Analysis(IReadOnlyList<BarInfo> bars, int[]? musicIds = null)
    {
        var music = new SongMusic { Tracks = [], BarCount = bars.Count, Meters = [.. Enumerable.Repeat((4, 4), bars.Count)] };
        return new SongAnalysis
        {
            Bars = bars,
            AnalysisMusic = music,
            OutputMusic = music,
            EmptyBars = new bool[bars.Count],
            EmptyInOutputTracks = new bool[bars.Count],
            Comparer = new FakeComparer(musicIds ?? Enumerable.Range(0, bars.Count).ToArray()),
        };
    }

    public static SongAnalysis Analysis(int barCount) => Analysis(PlainBars(barCount));

    public static List<int> AllBars(int barCount) => Enumerable.Range(0, barCount).ToList();

    /// <summary>Rules relaxed so each test turns on only the rule it checks.</summary>
    public static SplitSettings Settings(SplitMethod method) => new()
    {
        Method = method,
        MinimumBarsPerPart = 1,
        MaximumBarsPerPart = 100,
        SnapWithinBars = 0,
        KeepRepeatBlocksWhole = true,
        AllowShorterLastPart = true,
        LeaveOutEmptyBars = true,
    };

    public static SplitResult Split(SongAnalysis analysis, SplitSettings settings) =>
        Splitter.Split(analysis, AllBars(analysis.BarCount), settings);

    public static int[] PartSizes(SplitResult result) => result.Parts.Select(part => part.Bars.Count).ToArray();

    public static BoundaryReason[] StartReasons(SplitResult result) =>
        result.Parts.Select(part => part.StartReason).ToArray();
}
