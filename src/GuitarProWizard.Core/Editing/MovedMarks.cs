using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// After the music of a run of bars was laid out again, the marks of those bars follow it. A section marker goes to the bar that holds the start of its old
/// bar, and a tempo change and a mark that ties a recording to the score to their places in time. Repeats, endings, jumps, key changes and double lines move when their place is on a new bar line; one that
/// now falls inside a bar stays on its bar number, and <see cref="Message"/> names it. Kept for undo.
/// </summary>
internal sealed class MovedMarks
{
    private const double TickTolerance = 1;

    private sealed record BarMarks(
        MasterBar MasterBar, SectionMarker Marker, Section? Section, bool IsRepeatStart, double RepeatCount, double Endings, bool IsDouble, List<Direction> Jumps,
        KeySignature Key, KeySignatureType KeyType, List<(Bar Bar, KeySignature Key, KeySignatureType Type)> BarKeys,
        List<(Automation Mark, double Ratio)> Tempos, List<(Automation Mark, double Ratio)> SyncPoints);

    private readonly List<BarMarks> old;
    private readonly int first;
    private readonly int oldCount;
    private readonly List<double> oldStarts = [0];
    private readonly List<MasterBar> bars;
    private readonly List<double> starts = [0];
    private readonly List<string> stayed = [];

    public string Message => string.Join(" ", stayed);

    private MovedMarks(Score score, int first, double[] oldLengths, int newCount)
    {
        this.first = first;
        oldCount = oldLengths.Length;
        bars = score.MasterBars.Skip(first).Take(newCount).ToList();
        old = bars.Select(masterBar => Read(score, masterBar)).ToList();
        foreach (double length in oldLengths)
        {
            oldStarts.Add(oldStarts[^1] + length);
        }

        foreach (var masterBar in bars)
        {
            starts.Add(starts[^1] + masterBar.CalculateDuration());
        }
    }

    /// <summary>
    /// Moves the marks of the bars from <paramref name="first"/>: <paramref name="oldLengths"/> is how long the music of each old bar was, in ticks, and the
    /// music is now in <paramref name="newCount"/> bars.
    /// </summary>
    public static MovedMarks Move(Score score, int first, double[] oldLengths, int newCount)
    {
        var marks = new MovedMarks(score, first, oldLengths, newCount);
        marks.MoveSections();
        marks.MoveRepeats(score);
        marks.MoveLinesAndJumps();
        marks.MoveKeys(score);
        marks.MoveTempos();
        marks.MoveSyncPoints();
        score.RebuildRepeatGroups();
        return marks;
    }

    public void Undo(Score score)
    {
        foreach (var saved in old)
        {
            var masterBar = saved.MasterBar;
            if (masterBar.Section != saved.Section || SectionMarker.Of(masterBar) != saved.Marker)
            {
                saved.Marker.PutBack(masterBar, saved.Section);
            }

            (masterBar.IsRepeatStart, masterBar.RepeatCount, masterBar.AlternateEndings) = (saved.IsRepeatStart, saved.RepeatCount, saved.Endings);
            SetDouble(masterBar, saved.IsDouble);
            SetJumps(masterBar, saved.Jumps);
            SetKeys(saved, saved);
            masterBar.TempoAutomations.Clear();
            foreach (var (mark, ratio) in saved.Tempos)
            {
                mark.RatioPosition = ratio;
                masterBar.TempoAutomations.Add(mark);
            }

            if (HasSyncPoints)
            {
                saved.SyncPoints.ForEach(entry => entry.Mark.RatioPosition = entry.Ratio);
                SyncPointRule.SetFullList(masterBar, saved.SyncPoints.Select(entry => entry.Mark));
            }
        }

        score.RebuildRepeatGroups();
    }

    private static BarMarks Read(Score score, MasterBar masterBar) => new(
        masterBar, SectionMarker.Of(masterBar), masterBar.Section, masterBar.IsRepeatStart, masterBar.RepeatCount, masterBar.AlternateEndings,
        SetBarlineCommand.IsDouble(masterBar), JumpsOf(masterBar), masterBar.KeySignature, masterBar.KeySignatureType,
        BarLayout.StavesOf(score).Select(staff => staff.Bars[(int)masterBar.Index]).Select(bar => (bar, bar.KeySignature, bar.KeySignatureType)).ToList(),
        masterBar.TempoAutomations.Select(mark => (mark, mark.RatioPosition)).ToList(),
        SyncPointRule.FullListOf(masterBar).Select(mark => (mark, mark.RatioPosition)).ToList());

    private bool HasSyncPoints => old.Any(saved => saved.SyncPoints.Count > 0);

    /// <summary>The new bar (counted from the first of the run) that starts at the tick; -1 when the tick is inside a bar.</summary>
    private int BarStartingAt(double tick) => starts.Take(bars.Count).ToList().FindIndex(start => Math.Abs(start - tick) <= TickTolerance);

    /// <summary>The new bar that ends at the tick; -1 when the tick is inside a bar. The old run's end is the new run's end: the next bar follows both.</summary>
    private int BarEndingAt(double tick)
    {
        int found = starts.Skip(1).ToList().FindIndex(end => Math.Abs(end - tick) <= TickTolerance);
        return found < 0 && Math.Abs(oldStarts[^1] - tick) <= TickTolerance ? bars.Count - 1 : found;
    }

    private int BarHolding(double tick) => Math.Max(starts.Take(bars.Count).ToList().FindLastIndex(start => start <= tick + TickTolerance), 0);

    /// <summary>The target when the mark's place is a bar line (not -1), else the mark's old bar, which is then named in the message.</summary>
    private int Target(int target, int oldBar, string what)
    {
        if (target >= 0)
        {
            return target;
        }

        stayed.Add($"The {what} of bar {first + oldBar + 1} no longer falls on a bar line.");
        return oldBar;
    }

    /// <summary>Two markers that fall in one bar keep their order (the later goes to the next bar); when they do not fit the new bars they stay.</summary>
    private void MoveSections()
    {
        // A section without a name is a mark too: it starts a part of the song.
        var marked = Enumerable.Range(0, oldCount).Where(index => old[index].Section is not null || !old[index].Marker.IsEmpty).ToList();
        var targets = new List<int>();
        foreach (int index in marked)
        {
            int target = Math.Max(BarHolding(oldStarts[index]), targets.Count == 0 ? 0 : targets[^1] + 1);
            if (target >= bars.Count)
            {
                return;
            }

            targets.Add(target);
        }

        if (marked.Count == 0)
        {
            return;
        }

        bars.ForEach(masterBar => SectionMarker.None.WriteTo(masterBar));
        for (int place = 0; place < marked.Count; place++)
        {
            // The section itself goes along, so a name with a blank at its end stays as it was.
            old[marked[place]].Marker.PutBack(bars[targets[place]], old[marked[place]].Section);
        }
    }

    /// <summary>Repeat signs and endings; when moved ones would no longer fit together, all of them stay on their bars.</summary>
    private void MoveRepeats(Score score)
    {
        var onOldBars = new RepeatSnapshot(score);
        int namedBefore = stayed.Count;
        var starting = new HashSet<int>();
        var ending = new Dictionary<int, double>();
        var passes = new Dictionary<int, double>();
        bool isMerged = false;
        for (int index = 0; index < oldCount; index++)
        {
            var saved = old[index];
            if (saved.IsRepeatStart)
            {
                isMerged |= !starting.Add(Target(BarStartingAt(oldStarts[index]), index, "repeat start"));
            }

            if (saved.RepeatCount > 0)
            {
                isMerged |= !ending.TryAdd(Target(BarEndingAt(oldStarts[index + 1]), index, "repeat end"), saved.RepeatCount);
            }

            if (saved.Endings != 0)
            {
                isMerged |= !AddEnding(passes, index, saved.Endings);
            }
        }

        for (int index = 0; index < bars.Count; index++)
        {
            bars[index].IsRepeatStart = starting.Contains(index);
            bars[index].RepeatCount = ending.GetValueOrDefault(index);
            bars[index].AlternateEndings = passes.GetValueOrDefault(index);
        }

        if (isMerged || !onOldBars.Finish(score, []).Success)
        {
            onOldBars.Restore(score);
            stayed.RemoveRange(namedBefore, stayed.Count - namedBefore);
            stayed.Add("The repeats and endings stay on their bars: moved, they would no longer fit together.");
        }
    }

    /// <summary>An ending covers every new bar of its old bar; false when one of those bars has another ending already.</summary>
    private bool AddEnding(Dictionary<int, double> passes, int index, double mask)
    {
        int from = BarStartingAt(oldStarts[index]);
        int to = BarEndingAt(oldStarts[index + 1]);
        if (from < 0 || to < 0)
        {
            return passes.TryAdd(Target(-1, index, "ending"), mask);
        }

        return Enumerable.Range(from, to - from + 1).Count(bar => passes.TryAdd(bar, mask)) == to - from + 1;
    }

    private void MoveLinesAndJumps()
    {
        var doubles = new HashSet<int>();
        var jumps = bars.Select(_ => new List<Direction>()).ToList();
        for (int index = 0; index < oldCount; index++)
        {
            double end = oldStarts[index + 1];
            if (old[index].IsDouble)
            {
                doubles.Add(Target(BarEndingAt(end), index, "double line"));
            }

            if (old[index].Jumps.Count > 0)
            {
                jumps[Target(BarEndingAt(end), index, "jump")].AddRange(old[index].Jumps);
            }
        }

        for (int index = 0; index < bars.Count; index++)
        {
            SetDouble(bars[index], doubles.Contains(index));
            SetJumps(bars[index], jumps[index]);
        }
    }

    /// <summary>Every new bar takes the key of the last key change before it; the first old bar's key holds from the start.</summary>
    private void MoveKeys(Score score)
    {
        var changes = new List<(int Target, BarMarks Keys)> { (0, old[0]) };
        for (int index = 1; index < oldCount; index++)
        {
            if (!HasSameKeys(old[index], old[index - 1]))
            {
                changes.Add((Target(BarStartingAt(oldStarts[index]), index, "key change"), old[index]));
            }
        }

        for (int index = 0; index < bars.Count; index++)
        {
            SetKeys(old[index], changes.Last(change => change.Target <= index).Keys);
        }
    }

    private void MoveTempos()
    {
        var moved = PlacedInTime(saved => saved.Tempos);
        for (int index = 0; index < bars.Count; index++)
        {
            bars[index].TempoAutomations.Clear();
            moved[index].ForEach(bars[index].TempoAutomations.Add);
        }
    }

    private void MoveSyncPoints()
    {
        if (!HasSyncPoints)
        {
            return;
        }

        var moved = PlacedInTime(saved => saved.SyncPoints);
        for (int index = 0; index < bars.Count; index++)
        {
            SyncPointRule.SetFullList(bars[index], moved[index]);
        }
    }

    /// <summary>
    /// For each new bar, the marks of one kind that now lie in it, in their order, each with its new share of the bar set. A mark past the end of the
    /// new bars stays on its old bar.
    /// </summary>
    private List<List<Automation>> PlacedInTime(Func<BarMarks, List<(Automation Mark, double Ratio)>> marksOf)
    {
        var moved = bars.Select(_ => new List<(Automation Mark, double Ratio)>()).ToList();
        for (int index = 0; index < oldCount; index++)
        {
            double length = oldStarts[index + 1] - oldStarts[index];
            foreach (var (mark, ratio) in marksOf(old[index]))
            {
                double tick = oldStarts[index] + (ratio * length);
                if (tick >= starts[^1] - TickTolerance)
                {
                    moved[index].Add((mark, ratio));
                    continue;
                }

                int target = BarHolding(tick);
                double newRatio = Math.Max(tick - starts[target], 0) / (starts[target + 1] - starts[target]);
                moved[target].Add((mark, newRatio));
            }
        }

        var placed = new List<List<Automation>>();
        foreach (var inBar in moved)
        {
            var ordered = inBar.OrderBy(entry => entry.Ratio).ToList();
            ordered.ForEach(entry => entry.Mark.RatioPosition = entry.Ratio);
            placed.Add([.. ordered.Select(entry => entry.Mark)]);
        }

        return placed;
    }

    private static bool HasSameKeys(BarMarks one, BarMarks other) =>
        one.Key == other.Key && one.KeyType == other.KeyType
        && one.BarKeys.Select(entry => (entry.Key, entry.Type)).SequenceEqual(other.BarKeys.Select(entry => (entry.Key, entry.Type)));

    /// <summary>Gives the bar of <paramref name="target"/> (every staff of it) the keys of <paramref name="source"/>.</summary>
    private static void SetKeys(BarMarks target, BarMarks source)
    {
        (target.MasterBar.KeySignature, target.MasterBar.KeySignatureType) = (source.Key, source.KeyType);
        for (int staff = 0; staff < target.BarKeys.Count; staff++)
        {
            var bar = target.BarKeys[staff].Bar;
            (bar.KeySignature, bar.KeySignatureType) = (source.BarKeys[staff].Key, source.BarKeys[staff].Type);
        }
    }

    private static void SetDouble(MasterBar masterBar, bool isDouble)
    {
        if (SetBarlineCommand.IsDouble(masterBar) != isDouble)
        {
            SetBarlineCommand.SetDouble(masterBar, isDouble);
        }
    }

    /// <summary>The jump instructions of the bar; the signs they jump to belong to its section marker.</summary>
    private static List<Direction> JumpsOf(MasterBar masterBar) =>
        Enum.GetValues<Direction>()
            .Where(direction => SectionMarker.Signs.All(sign => sign.Direction != direction) && masterBar.Directions?.Has(direction) == true).ToList();

    private static void SetJumps(MasterBar masterBar, List<Direction> wanted)
    {
        var current = JumpsOf(masterBar);
        current.Except(wanted).ToList().ForEach(direction => masterBar.Directions!.Delete(direction));
        wanted.Except(current).ToList().ForEach(masterBar.AddDirection);
    }
}
