using GuitarProWizard.Core.Analysis;

namespace GuitarProWizard.Core.Splitting;

/// <summary>Answers "does a section or repeat block start between these two bars?" for one song.</summary>
public sealed class SplitBoundaries
{
    private const int Outside = -1;

    private readonly SongAnalysis analysis;
    private readonly int[] sectionIndexByBar;
    private readonly int[] repeatBlockIndexByBar;

    public SplitBoundaries(SongAnalysis analysis)
    {
        this.analysis = analysis;
        sectionIndexByBar = BuildIndex(analysis.BarCount, analysis.Sections.Select(s => (s.StartBar, s.EndBar)));
        repeatBlockIndexByBar = BuildIndex(analysis.BarCount, analysis.RepeatBlocks.Select(b => (b.StartBar, b.EndBar)));
    }

    public bool StartsSection(int previousBar, int bar) =>
        sectionIndexByBar[bar] != Outside && sectionIndexByBar[bar] != sectionIndexByBar[previousBar];

    /// <summary>True when the bars are in different repeat blocks, or one is inside a block and the other is not.</summary>
    public bool StartsRepeatBoundary(int previousBar, int bar) =>
        repeatBlockIndexByBar[bar] != repeatBlockIndexByBar[previousBar];

    /// <summary>The repeat block that holds both bars, or null.</summary>
    public RepeatBlock? SharedRepeatBlock(int previousBar, int bar)
    {
        int blockIndex = repeatBlockIndexByBar[bar];
        if (blockIndex == Outside || blockIndex != repeatBlockIndexByBar[previousBar])
        {
            return null;
        }

        return analysis.RepeatBlocks[blockIndex];
    }

    /// <summary>Section or repeat reason for a cut between the bars, or null when nothing starts there.</summary>
    public BoundaryReason? ReasonBetween(int previousBar, int bar)
    {
        if (StartsSection(previousBar, bar))
        {
            return SectionReason(bar);
        }

        return StartsRepeatBoundary(previousBar, bar) ? BoundaryReason.Repeat : null;
    }

    /// <summary>The reason of the section holding the bar; a section at the song start counts as a marker/music start.</summary>
    public BoundaryReason SectionReason(int bar)
    {
        var reason = analysis.Sections[sectionIndexByBar[bar]].Reason;
        return reason == BoundaryReason.SongStart ? BoundaryReason.Music : reason;
    }

    public string SectionNameOf(int bar)
    {
        int sectionIndex = sectionIndexByBar[bar];
        return sectionIndex == Outside ? "" : analysis.Sections[sectionIndex].Name;
    }

    /// <summary>result[bar] = index of the range holding the bar, or Outside.</summary>
    private static int[] BuildIndex(int barCount, IEnumerable<(int StartBar, int EndBar)> ranges)
    {
        var indexByBar = Enumerable.Repeat(Outside, barCount).ToArray();
        int rangeIndex = 0;
        foreach (var range in ranges)
        {
            int firstBar = Math.Max(0, range.StartBar);
            int lastBar = Math.Min(barCount - 1, range.EndBar);
            for (int bar = firstBar; bar <= lastBar; bar++)
            {
                indexByBar[bar] = rangeIndex;
            }

            rangeIndex++;
        }

        return indexByBar;
    }
}
