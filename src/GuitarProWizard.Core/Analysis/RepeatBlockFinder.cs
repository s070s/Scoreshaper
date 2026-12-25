using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Analysis;

/// <summary>
/// Repeat blocks from repeat start/end signs. Which start an end belongs to is the player's rule (see
/// <see cref="RepeatPlayOrder"/>), so repeats may lie inside each other and several ends may share one start. A repeat
/// without a start sign starts at bar 0 or after the previous block. Alternate-ending bars right after a block belong to
/// that block. An inner block is listed before the block around it.
/// </summary>
public static class RepeatBlockFinder
{
    public static List<RepeatBlock> Find(IReadOnlyList<BarInfo> bars) => Read(bars).Blocks;

    /// <summary>For each bar with a repeat end: the bar its repeat begins on.</summary>
    public static IReadOnlyDictionary<int, int> FindStartOfEachEnd(IReadOnlyList<BarInfo> bars) => Read(bars).StartOfEachEnd;

    private static (List<RepeatBlock> Blocks, Dictionary<int, int> StartOfEachEnd) Read(IReadOnlyList<BarInfo> bars)
    {
        var startSigns = RepeatPlayOrder.StartSignOfEachEnd(bars);
        var blocksByStart = new Dictionary<int, RepeatBlock>();
        var startOfEachEnd = new Dictionary<int, int>();
        // The block an alternate ending that follows it would join.
        RepeatBlock? lastBlock = null;
        int nextFreeBar = 0;
        foreach (var bar in bars)
        {
            bool extends = !bar.IsRepeatStart && ExtendsBlock(lastBlock, bar);
            if (extends)
            {
                lastBlock = lastBlock! with { EndBar = bar.Index };
                blocksByStart[lastBlock.StartBar] = lastBlock;
                nextFreeBar = bar.Index + 1;
            }

            if (!bar.IsRepeatEnd)
            {
                continue;
            }

            int startBar = startSigns.GetValueOrDefault(bar.Index, extends ? lastBlock!.StartBar : nextFreeBar);
            startOfEachEnd[bar.Index] = startBar;
            var block = new RepeatBlock(startBar, bar.Index, bar.RepeatCount);
            blocksByStart[startBar] = block;
            // The end of an outer repeat can sit on an inner block's ending; the next ending still joins the inner block.
            lastBlock = extends ? lastBlock : block;
            nextFreeBar = bar.Index + 1;
        }

        var blocks = blocksByStart.Values.OrderBy(block => block.EndBar).ThenByDescending(block => block.StartBar).ToList();
        return (blocks, startOfEachEnd);
    }

    /// <summary>An alternate ending that directly follows a block (e.g. "2." after "1.") is part of that block.</summary>
    private static bool ExtendsBlock(RepeatBlock? block, BarInfo bar) =>
        block is not null && bar.AlternateEndings != 0 && block.EndBar == bar.Index - 1;
}
