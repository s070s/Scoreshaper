using AlphaTab.Model;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// After a D.C. or D.S. a musician plays a repeat once and takes its last ending; alphaTab's player looks at no ending any more and plays them all.
/// </summary>
internal static class JumpEndings
{
    internal static readonly HashSet<Direction> JumpsBack = [.. JumpCheck.Instructions.Except([Direction.JumpDaCoda, Direction.JumpDaDoubleCoda])];

    /// <summary>The played bar indexes without the earlier endings that were played after the jump; null when none was.</summary>
    public static List<int>? OrderWithoutEarlierEndings(Score score, IReadOnlyList<int> playedOrder)
    {
        int jumpAt = playedOrder.ToList().FindIndex(bar => score.MasterBars[bar].Directions is { } signs && JumpsBack.Any(signs.Has));
        if (jumpAt < 0)
        {
            return null;
        }

        // Only repeats before the bar with the jump: behind it the endings are played for the first time.
        var earlier = EarlierEndings(score.MasterBars, lastBar: playedOrder[jumpAt]);
        var order = playedOrder.Where((bar, pass) => pass <= jumpAt || !earlier.Contains(bar)).ToList();
        return order.Count == playedOrder.Count ? null : order;
    }

    /// <summary>The bars of each ending that a later ending of the same repeat follows, up to <paramref name="lastBar"/>.</summary>
    internal static HashSet<int> EarlierEndings(IList<MasterBar> bars, int lastBar)
    {
        var earlier = new HashSet<int>();
        var waiting = new List<int>();
        int waitingEnding = 0;
        int ending = 0;
        for (int index = 0; index <= lastBar; index++)
        {
            var bar = bars[index];
            int mark = (int)bar.AlternateEndings;
            ending = mark != 0 ? mark : bar.IsRepeatStart ? 0 : ending;
            // Outside an ending, or at an ending with a lower number, the endings before belong to a repeat that is over.
            if (bar.IsRepeatStart || ending < waitingEnding)
            {
                waiting.Clear();
            }
            else if (ending > waitingEnding)
            {
                earlier.UnionWith(waiting);
                waiting.Clear();
            }

            waitingEnding = ending;
            if (ending != 0)
            {
                waiting.Add(index);
            }

            ending = bar.RepeatCount > 0 ? 0 : ending;
        }

        return earlier;
    }
}
