using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Analysis;

/// <summary>
/// Repeat blocks from repeat start/end signs (a repeat end without start starts at bar 0 or after the previous block).
/// Alternate-ending bars right after a block belong to that block.
/// </summary>
public static class RepeatBlockFinder
{
    private const int NoOpenStart = -1;

    public static List<RepeatBlock> Find(IReadOnlyList<BarInfo> bars)
    {
        var blocks = new List<RepeatBlock>();
        int openStart = NoOpenStart;
        int nextFreeBar = 0;
        foreach (var bar in bars)
        {
            if (bar.IsRepeatStart)
            {
                openStart = bar.Index;
            }

            if (openStart == NoOpenStart && ExtendsPreviousBlock(blocks, bar))
            {
                var previousBlock = blocks[^1];
                blocks[^1] = previousBlock with { EndBar = bar.Index };
                nextFreeBar = bar.Index + 1;
                continue;
            }

            if (!bar.IsRepeatEnd)
            {
                continue;
            }

            int startBar = openStart == NoOpenStart ? nextFreeBar : openStart;
            blocks.Add(new RepeatBlock(startBar, bar.Index, bar.RepeatCount));
            openStart = NoOpenStart;
            nextFreeBar = bar.Index + 1;
        }

        return blocks;
    }

    /// <summary>An alternate ending that directly follows a block (e.g. "2." after "1.") is part of that block.</summary>
    private static bool ExtendsPreviousBlock(List<RepeatBlock> blocks, BarInfo bar)
    {
        if (blocks.Count == 0 || bar.AlternateEndings == 0)
        {
            return false;
        }

        return blocks[^1].EndBar == bar.Index - 1;
    }
}
