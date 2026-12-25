using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Building;

/// <summary>
/// Walks the bars the way the player (alphaTab's MidiPlaybackController) does: repeats may lie inside each other, several
/// repeat ends may belong to one start, and each end counts its own passes.
/// The player gets one case wrong, so it is read the way written music is read: when several endings each have their own
/// repeat sign, the endings decide, and the repeat goes back while an ending for a later pass follows.
/// </summary>
internal sealed class RepeatPlayOrder
{
    /// <summary>A repeat start and the bars whose repeat sign belongs to it.</summary>
    private sealed record RepeatSigns(int Start)
    {
        public List<int> Ends { get; } = [];
    }

    /// <summary>A repeat that is being played. Each of its ends counts how often it has gone back.</summary>
    private sealed class OpenRepeat(RepeatSigns signs, bool endingsHaveSigns)
    {
        public RepeatSigns Signs { get; } = signs;

        public bool EndingsHaveSigns { get; } = endingsHaveSigns;

        public int[] Passes { get; } = new int[signs.Ends.Count];

        /// <summary>The place in <see cref="RepeatSigns.Ends"/> of the end that comes next.</summary>
        public int NextEnd { get; set; }

        public int Pass => Passes[NextEnd];
    }

    private readonly IReadOnlyList<BarInfo> bars;
    private readonly int[] namedEndings;
    private readonly int[] runningEndings;
    private readonly Dictionary<int, RepeatSigns> repeatsByStart;
    private readonly Stack<OpenRepeat> open = new();

    /// <summary>The ending the walk is in; 0 outside endings.</summary>
    private int ending;

    public RepeatPlayOrder(IReadOnlyList<BarInfo> bars)
    {
        this.bars = bars;
        (namedEndings, runningEndings) = ReadEndings(bars);
        repeatsByStart = ReadRepeats(bars);
    }

    /// <summary>Endings leave bars out, so more bars are walked through than are played.</summary>
    private const int StepsPerPlayedBar = 32;

    /// <summary>The bar indexes in play order; null when they are more than <paramref name="mostBars"/>, so that nothing is cut off unsaid.</summary>
    public List<int>? Read(int mostBars)
    {
        var order = new List<int>();
        int index = 0;
        for (int step = 0; index < bars.Count; step++)
        {
            index = PlayBar(index, order);
            if (order.Count > mostBars || step >= mostBars * StepsPerPlayedBar)
            {
                return null;
            }
        }

        return order;
    }

    /// <summary>True when the player (alphaTab) plays these repeats otherwise than they are read here: the endings decide somewhere.</summary>
    public bool EndingsDecideSomewhere => repeatsByStart.Values.Any(EndingsDecide);

    /// <summary>Plays or skips one bar and returns the bar that comes next.</summary>
    public int PlayBar(int index, List<int> order)
    {
        OpenRepeatAt(index);
        open.TryPeek(out var repeat);
        if (repeat is not null && NamesTheEnding(repeat, index))
        {
            ending = namedEndings[index];
        }

        bool played = repeat is null || ending == 0 || (ending & PassBit(repeat.Pass)) != 0;
        if (played)
        {
            order.Add(index);
        }

        bool endingDecides = repeat is { EndingsHaveSigns: true } && ending != 0;
        return endingDecides ? NextAfterSignedEnding(index, repeat!, played) : NextByRepeatCount(index, repeat);
    }

    private void OpenRepeatAt(int index)
    {
        bool startsRepeat = repeatsByStart.TryGetValue(index, out var signs) && open.All(repeat => repeat.Signs.Start != index);
        if (!startsRepeat)
        {
            return;
        }

        open.Push(new OpenRepeat(signs!, EndingsDecide(signs!)));
        ending = 0;
    }

    private bool NamesTheEnding(OpenRepeat repeat, int index)
    {
        // Where the endings decide, the bar a repeat starts on belongs to every pass, even when it also names an ending.
        bool isSharedFirstBar = repeat.EndingsHaveSigns && index == repeat.Signs.Start;
        return namedEndings[index] != 0 && !isSharedFirstBar;
    }

    /// <summary>The player's rule: a repeat sign goes back until its count is reached, whatever endings were played.</summary>
    private int NextByRepeatCount(int index, OpenRepeat? repeat)
    {
        int count = bars[index].RepeatCount;
        if (repeat is null || count <= 1)
        {
            return index + 1;
        }

        if (repeat.Pass < count - 1)
        {
            repeat.Passes[repeat.NextEnd]++;
            // The ends before this one are played through again, so they count from the beginning.
            Array.Clear(repeat.Passes, 0, repeat.NextEnd);
            repeat.NextEnd = 0;
            ending = 0;
            return repeat.Signs.Start;
        }

        if (repeat.NextEnd < repeat.Signs.Ends.Count - 1)
        {
            repeat.NextEnd++;
        }
        else
        {
            open.Pop();
        }

        return index + 1;
    }

    private int NextAfterSignedEnding(int index, OpenRepeat repeat, bool played)
    {
        bool isRepeatEnd = bars[index].IsRepeatEnd;
        if (!played)
        {
            // A skipped ending's repeat sign closes that ending.
            ending = isRepeatEnd ? 0 : ending;
            return index + 1;
        }

        if (!HasEndingForPass(index, repeat.Pass + 1))
        {
            CloseAfterLastEnding(index, repeat);
            return index + 1;
        }

        if (isRepeatEnd || NextBarNamesAnEnding(index))
        {
            repeat.Passes[repeat.NextEnd]++;
            ending = 0;
            return repeat.Signs.Start;
        }

        return index + 1;
    }

    /// <summary>The repeat is over at its last ending; repeat signs that follow go back to the bar after this one.</summary>
    private void CloseAfterLastEnding(int index, OpenRepeat repeat)
    {
        open.Pop();
        ending = 0;
        var laterEnds = repeat.Signs.Ends.Where(end => end > index).ToList();
        if (laterEnds.Count == 0)
        {
            return;
        }

        var signs = new RepeatSigns(index + 1);
        signs.Ends.AddRange(laterEnds);
        open.Push(new OpenRepeat(signs, endingsHaveSigns: false));
    }

    private bool NextBarNamesAnEnding(int index) => index + 1 < bars.Count && namedEndings[index + 1] != 0;

    /// <summary>True when the current ending, or one of the endings after it, is played on the given pass.</summary>
    private bool HasEndingForPass(int index, int pass)
    {
        int bit = PassBit(pass);
        if ((ending & bit) != 0)
        {
            return true;
        }

        for (int later = index + 1; later < bars.Count; later++)
        {
            if (namedEndings[later] != 0)
            {
                if ((namedEndings[later] & bit) != 0)
                {
                    return true;
                }

                continue;
            }

            // An unmarked bar still belongs to the ending before it, unless that ending was closed by a repeat sign.
            if (bars[later - 1].IsRepeatEnd)
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>
    /// True when several endings have their own repeat sign, or when an ending that holds up to its sign's last time ("1. 2." with a sign for two times) is
    /// followed by an ending for a later time: the sign's count alone would not reach that one.
    /// </summary>
    private bool EndingsDecide(RepeatSigns signs) =>
        signs.Ends.Select(end => runningEndings[end]).Where(running => running != 0).Distinct().Count() > 1
        || signs.Ends.Any(IsFollowedByALaterEnding);

    private bool IsFollowedByALaterEnding(int end)
    {
        int count = bars[end].RepeatCount;
        bool holdsOnTheLastTime = count > 1 && (runningEndings[end] & PassBit(count - 1)) != 0;
        return holdsOnTheLastTime && NextBarNamesAnEnding(end) && (namedEndings[end + 1] & PassBit(count)) != 0;
    }

    private static int PassBit(int pass) => pass < 31 ? 1 << pass : 0;

    /// <summary>
    /// Named holds each ending's mark on its first bar only: the same mark on a later bar of the running ending (as MusicXML
    /// and the Editor write it) only carries the ending on. Running holds the ending each bar lies in, up to its repeat sign.
    /// </summary>
    private static (int[] Named, int[] Running) ReadEndings(IReadOnlyList<BarInfo> bars)
    {
        var named = new int[bars.Count];
        var running = new int[bars.Count];
        int current = 0;
        for (int index = 0; index < bars.Count; index++)
        {
            var bar = bars[index];
            current = bar.IsRepeatStart ? 0 : current;
            int mark = bar.AlternateEndings;
            if (mark != 0 && mark != current)
            {
                named[index] = mark;
                current = mark;
            }

            running[index] = current;
            current = bar.IsRepeatEnd ? 0 : current;
        }

        return (named, running);
    }

    /// <summary>
    /// For each bar with a repeat end that belongs to a start sign: the bar with that sign. Ends of a repeat without a
    /// start sign are not listed.
    /// </summary>
    internal static Dictionary<int, int> StartSignOfEachEnd(IReadOnlyList<BarInfo> bars) =>
        ReadRepeats(bars).Values.Where(signs => bars[signs.Start].IsRepeatStart)
            .SelectMany(signs => signs.Ends, (signs, end) => (End: end, signs.Start))
            .ToDictionary(pair => pair.End, pair => pair.Start);

    /// <summary>Groups repeat starts and ends as alphaTab does (Score.AddMasterBar); a start without any end is left out.</summary>
    private static Dictionary<int, RepeatSigns> ReadRepeats(IReadOnlyList<BarInfo> bars)
    {
        var all = new List<RepeatSigns>();
        var nested = new Stack<RepeatSigns>();
        RepeatSigns? current = null;
        int openedByStartSign = 0;
        for (int index = 0; index < bars.Count; index++)
        {
            var bar = bars[index];
            if (bar.IsRepeatStart && current is { Ends.Count: > 0 })
            {
                nested.Pop();
                openedByStartSign--;
            }

            if (bar.IsRepeatStart || current is null)
            {
                current = new RepeatSigns(index);
                nested.Push(current);
                all.Add(current);
                openedByStartSign += bar.IsRepeatStart ? 1 : 0;
            }

            if (!bar.IsRepeatEnd)
            {
                continue;
            }

            current.Ends.Add(index);
            if (openedByStartSign > 1)
            {
                nested.Pop();
                openedByStartSign--;
                nested.TryPeek(out current);
            }
        }

        return all.Where(signs => signs.Ends.Count > 0).ToDictionary(signs => signs.Start);
    }
}
