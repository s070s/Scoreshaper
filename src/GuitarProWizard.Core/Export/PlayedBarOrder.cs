using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// The order the bars are played in, where alphaTab's player does not play them as written: it jumps on a D.C. or D.S. before it repeats the bar of the
/// jump, takes no repeat and no second jump after one, and counts each repeat sign of several endings alone.
/// </summary>
internal static class PlayedBarOrder
{
    private const int StepsPerPlayedBar = 32;

    /// <summary>The bar indexes to play instead of <paramref name="playerOrder"/>; null when the player's own order is right.</summary>
    public static List<int>? Correction(Score score, IReadOnlyList<int> playerOrder)
    {
        var bars = BarInfoReader.Read(score);
        var jumps = Enumerable.Range(0, score.MasterBars.Count).Where(index => JumpBackOf(score.MasterBars[index]) is not null).ToList();
        // Only where the two can differ: every other song keeps the player's order, and so its bytes.
        bool hasRepeatsOrJumpsBehindAJump = jumps.Count > 0 && (jumps.Count > 1 || bars.Skip(jumps[0]).Any(bar => bar.IsRepeatEnd));
        bool canDiffer = hasRepeatsOrJumpsBehindAJump || new RepeatPlayOrder(bars).EndingsDecideSomewhere;
        if (canDiffer && new Walk(score, bars).Read() is { } order)
        {
            return order.SequenceEqual(playerOrder) ? null : order;
        }

        return JumpEndings.OrderWithoutEarlierEndings(score, playerOrder);
    }

    /// <summary>
    /// The bar indexes as a musician plays them, from the signs alone (no player run): repeats, endings and jumps. A song whose signs cannot be followed
    /// gives its repeats only, and one whose repeats are too long to write out gives the written bars.
    /// </summary>
    public static List<int> Read(Score score)
    {
        var bars = BarInfoReader.Read(score);
        return new Walk(score, bars).Read()
            ?? new RepeatPlayOrder(bars).Read(Midi.BarLayout.MostBars)
            ?? [.. Enumerable.Range(0, bars.Count)];
    }

    private static Direction? JumpBackOf(MasterBar bar) =>
        JumpEndings.JumpsBack.Where(jump => bar.Directions?.Has(jump) == true).Select(jump => (Direction?)jump).FirstOrDefault();

    /// <summary>
    /// Reads the song as a musician does: a jump is taken when the repeat of its bar is done, after it each bar is played once up to the bar with the jump,
    /// and behind that bar repeats, endings and later jumps count again. A Fine or a To Coda that a jump asks for is waited for.
    /// </summary>
    private sealed class Walk(Score score, IReadOnlyList<BarInfo> bars)
    {
        private readonly List<int> order = [];
        private RepeatPlayOrder repeats = new(bars);
        private HashSet<int> skippedEndings = [];

        /// <summary>Up to this bar each bar is played once; -1 before any jump.</summary>
        private int onceUntil = -1;

        /// <summary>The Fine or Coda the last "al" jump asks for.</summary>
        private Direction? waitingFor;

        /// <summary>Null when the song cannot be read this way (it would not end, or no jump was reached): the player's order stays.</summary>
        public List<int>? Read()
        {
            int index = 0;
            for (int step = 0; index < bars.Count; step++)
            {
                if (order.Count > Midi.BarLayout.MostBars || step > Midi.BarLayout.MostBars * StepsPerPlayedBar)
                {
                    return null;
                }

                int playedBefore = order.Count;
                int next = PlayBar(index);
                if (order.Count == playedBefore || next != index + 1)
                {
                    index = next;
                    continue;
                }

                if (waitingFor == Direction.TargetFine && Has(index, Direction.TargetFine))
                {
                    break;
                }

                index = BarAfter(index);
            }

            bool missedEveryJump = onceUntil < 0 && score.MasterBars.Any(bar => JumpBackOf(bar) is not null);
            return missedEveryJump ? null : order;
        }

        private int PlayBar(int index)
        {
            if (index > onceUntil)
            {
                return repeats.PlayBar(index, order);
            }

            if (!skippedEndings.Contains(index))
            {
                order.Add(index);
            }

            return index + 1;
        }

        /// <summary>Where the music goes on after a bar that is done: to the Coda, back to the start or the Segno, or to the next bar.</summary>
        private int BarAfter(int index)
        {
            if (CodaFrom(index) is { } coda)
            {
                waitingFor = null;
                repeats = new RepeatPlayOrder(bars);
                return coda;
            }

            if (index <= onceUntil || JumpBackOf(score.MasterBars[index]) is not { } jump || StartOf(index, jump) is not { } start)
            {
                return index + 1;
            }

            onceUntil = index;
            waitingFor = JumpCheck.SignsOf(jump)
                .Where(sign => sign is Direction.TargetFine or Direction.TargetCoda or Direction.TargetDoubleCoda)
                .Select(sign => (Direction?)sign)
                .FirstOrDefault();
            skippedEndings = JumpEndings.EarlierEndings(score.MasterBars, lastBar: index);
            repeats = new RepeatPlayOrder(bars);
            return start;
        }

        /// <summary>The Coda to go to when this bar is the "To Coda" that was waited for.</summary>
        private int? CodaFrom(int index)
        {
            if (waitingFor is not (Direction.TargetCoda or Direction.TargetDoubleCoda))
            {
                return null;
            }

            var leaves = waitingFor == Direction.TargetCoda ? Direction.JumpDaCoda : Direction.JumpDaDoubleCoda;
            return Has(index, leaves) ? FirstFrom(index, waitingFor.Value) ?? LastUpTo(index, waitingFor.Value) : null;
        }

        /// <summary>The first bar for a D.C., else the Segno: the nearest one before the jump, else after it.</summary>
        private int? StartOf(int index, Direction jump)
        {
            if (JumpCheck.GoesToStart(jump))
            {
                return 0;
            }

            var segno = JumpCheck.SignsOf(jump).First();
            return LastUpTo(index, segno) ?? FirstFrom(index, segno);
        }

        private bool Has(int index, Direction sign) => score.MasterBars[index].Directions?.Has(sign) == true;

        private int? FirstFrom(int from, Direction sign) =>
            Enumerable.Range(from, bars.Count - from).Where(index => Has(index, sign)).Select(index => (int?)index).FirstOrDefault();

        private int? LastUpTo(int to, Direction sign) =>
            Enumerable.Range(0, to + 1).Where(index => Has(index, sign)).Select(index => (int?)index).LastOrDefault();
    }
}
