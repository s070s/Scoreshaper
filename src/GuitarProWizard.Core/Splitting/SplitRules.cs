using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Splitting;

/// <summary>Shared rules from spec 5.2: snap, keep repeat blocks whole, minimum and maximum bars per part.</summary>
public static class SplitRules
{
    private const int SectionPriority = 3;
    private const int RepeatPriority = 2;
    private const int GridPriority = 1;
    private const int GridBars = 4;

    /// <summary>Turns cut positions into parts; the first part starts at the song start.</summary>
    public static List<PartDraft> PartsFromCuts(IReadOnlyList<int> bars, List<Cut> cuts)
    {
        var parts = new List<PartDraft>();
        if (bars.Count == 0)
        {
            return parts;
        }

        int startPosition = 0;
        var startReason = BoundaryReason.SongStart;
        foreach (var cut in cuts)
        {
            parts.Add(new PartDraft(Slice(bars, startPosition, cut.Position), startReason));
            startPosition = cut.Position;
            startReason = cut.Reason;
        }

        parts.Add(new PartDraft(Slice(bars, startPosition, bars.Count), startReason));
        return parts;
    }

    /// <summary>
    /// Moves each cut to the nearest section/repeat boundary within ± "within" bars (tie → earlier), but never so far
    /// that the part before it gets longer than the maximum.
    /// </summary>
    public static List<Cut> Snap(SplitContext context, IReadOnlyList<int> bars, List<Cut> cuts)
    {
        int within = context.Settings.SnapWithinBars;
        if (within <= 0)
        {
            return cuts;
        }

        int maximum = Math.Max(1, context.Settings.MaximumBarsPerPart);
        var snapped = new List<Cut>();
        int previousPosition = 0;
        foreach (var cut in cuts)
        {
            int latestPosition = previousPosition + maximum;
            var nearest = FindNearestBoundary(context.Boundaries, bars, cut, within, previousPosition, latestPosition) ?? cut;
            if (nearest.Position <= previousPosition)
            {
                continue;
            }

            snapped.Add(nearest);
            previousPosition = nearest.Position;
        }

        return snapped;
    }

    /// <summary>Never cut inside a repeat block, unless it is longer than the maximum (then warn).</summary>
    public static void KeepRepeatBlocksWhole(List<PartDraft> parts, SplitContext context, List<string> warnings)
    {
        if (!context.Settings.KeepRepeatBlocksWhole)
        {
            return;
        }

        int index = 1;
        while (index < parts.Count)
        {
            var previous = parts[index - 1];
            var current = parts[index];
            var block = context.Boundaries.SharedRepeatBlock(previous.Bars[^1], current.Bars[0]);
            if (block == null)
            {
                index++;
                continue;
            }

            if (IsTooLong(block, context))
            {
                AddBlockCutWarning(block, context, warnings);
                index++;
                continue;
            }

            MoveBlockBarsForward(previous, current, block);
            if (previous.Bars.Count > 0)
            {
                index++;
                continue;
            }

            // The whole previous part was inside the block, so the current part takes over its start.
            current.StartReason = previous.StartReason;
            parts.RemoveAt(index - 1);
            index = Math.Max(1, index - 1);
        }
    }

    /// <summary>A short part joins the previous part (the first joins the next); a short last part stays when allowed.</summary>
    public static void JoinShortParts(List<PartDraft> parts, SplitSettings settings)
    {
        int minimum = settings.MinimumBarsPerPart;
        int index = 0;
        while (index < parts.Count && parts.Count > 1)
        {
            var part = parts[index];
            bool isLast = index == parts.Count - 1;
            bool keep = part.Bars.Count >= minimum || (isLast && settings.AllowShorterLastPart);
            if (keep)
            {
                index++;
                continue;
            }

            if (index == 0)
            {
                parts[1].Bars.InsertRange(0, part.Bars);
                parts[1].StartReason = part.StartReason;
                parts.RemoveAt(0);
                continue;
            }

            parts[index - 1].Bars.AddRange(part.Bars);
            parts.RemoveAt(index);
        }
    }

    /// <summary>
    /// A longer part is cut at the best boundary inside it (section > repeat > 4-bar grid), else into even pieces.
    /// A cut through a repeat block adds a warning.
    /// </summary>
    public static List<PartDraft> CutLongParts(List<PartDraft> parts, SplitContext context, List<string> warnings)
    {
        int maximum = Math.Max(1, context.Settings.MaximumBarsPerPart);
        var result = new List<PartDraft>();
        foreach (var part in parts)
        {
            var remaining = part;
            while (remaining.Bars.Count > maximum)
            {
                var cut = FindBestCutInside(remaining.Bars, context, maximum);
                WarnIfRepeatBlockIsCut(remaining.Bars, cut.Position, context, warnings);
                result.Add(new PartDraft(remaining.Bars.GetRange(0, cut.Position), remaining.StartReason));
                remaining = new PartDraft(remaining.Bars.GetRange(cut.Position, remaining.Bars.Count - cut.Position), cut.Reason);
            }

            result.Add(remaining);
        }

        return result;
    }

    private static List<int> Slice(IReadOnlyList<int> bars, int startPosition, int endPosition)
    {
        var slice = new List<int>(endPosition - startPosition);
        for (int position = startPosition; position < endPosition; position++)
        {
            slice.Add(bars[position]);
        }

        return slice;
    }

    private static Cut? FindNearestBoundary(
        SplitBoundaries boundaries, IReadOnlyList<int> bars, Cut cut, int within, int previousPosition, int latestPosition)
    {
        for (int distance = 0; distance <= within; distance++)
        {
            var earlier = BoundaryAt(boundaries, bars, cut.Position - distance, previousPosition, latestPosition);
            if (earlier != null)
            {
                return earlier;
            }

            var later = BoundaryAt(boundaries, bars, cut.Position + distance, previousPosition, latestPosition);
            if (later != null)
            {
                return later;
            }
        }

        return null;
    }

    /// <summary>A section/repeat cut at this position, or null when there is none or the position is out of range.</summary>
    private static Cut? BoundaryAt(
        SplitBoundaries boundaries, IReadOnlyList<int> bars, int position, int previousPosition, int latestPosition)
    {
        if (position <= previousPosition || position >= bars.Count || position > latestPosition)
        {
            return null;
        }

        var reason = boundaries.ReasonBetween(bars[position - 1], bars[position]);
        return reason == null ? null : new Cut(position, reason.Value);
    }

    private static bool IsTooLong(RepeatBlock block, SplitContext context) => block.BarCount > context.Settings.MaximumBarsPerPart;

    /// <summary>Warns once per block when a cut really lands inside a repeat block that should be kept whole.</summary>
    private static void WarnIfRepeatBlockIsCut(List<int> bars, int position, SplitContext context, List<string> warnings)
    {
        var block = context.Boundaries.SharedRepeatBlock(bars[position - 1], bars[position]);
        if (context.Settings.KeepRepeatBlocksWhole && block != null)
        {
            AddBlockCutWarning(block, context, warnings);
        }
    }

    private static void AddBlockCutWarning(RepeatBlock block, SplitContext context, List<string> warnings)
    {
        string warning = $"Repeat block bars {block.StartBar + 1}-{block.EndBar + 1} was cut, because a part may have at "
            + $"most {context.Settings.MaximumBarsPerPart} bars.";
        if (!warnings.Contains(warning))
        {
            warnings.Add(warning);
        }
    }

    private static void MoveBlockBarsForward(PartDraft previous, PartDraft current, RepeatBlock block)
    {
        while (previous.Bars.Count > 0 && block.Contains(previous.Bars[^1]))
        {
            current.Bars.Insert(0, previous.Bars[^1]);
            previous.Bars.RemoveAt(previous.Bars.Count - 1);
        }

        current.StartReason = BoundaryReason.Repeat;
    }

    /// <summary>Best cut in the first "maximum" bars that leaves at least the minimum on both sides when possible (tie → latest).</summary>
    private static Cut FindBestCutInside(List<int> bars, SplitContext context, int maximum)
    {
        int minimum = Math.Min(Math.Max(1, context.Settings.MinimumBarsPerPart), maximum);
        int lastCandidate = maximum;
        if (bars.Count - minimum >= minimum)
        {
            lastCandidate = Math.Min(maximum, bars.Count - minimum);
        }

        var best = new Cut(FallbackCutPosition(bars, context, minimum, maximum, lastCandidate), BoundaryReason.Maximum);
        int bestPriority = 0;
        for (int position = minimum; position <= lastCandidate; position++)
        {
            int priority = CutPriority(bars, position, context);
            if (priority < bestPriority || priority == 0)
            {
                continue;
            }

            bestPriority = priority;
            best = new Cut(position, ReasonForPriority(bars, position, context, priority));
        }

        return best;
    }

    /// <summary>
    /// With no good boundary: even pieces (so the rest keeps the minimum), moved to the nearest place outside a repeat
    /// block that fits in a part.
    /// </summary>
    private static int FallbackCutPosition(List<int> bars, SplitContext context, int minimum, int maximum, int lastCandidate)
    {
        int evenCut = Math.Min(CutRules.EvenCutLength(bars.Count, minimum, maximum), lastCandidate);
        for (int distance = 0; distance < maximum; distance++)
        {
            foreach (int position in new[] { evenCut - distance, evenCut + distance })
            {
                bool inRange = position >= 1 && position <= maximum && position < bars.Count;
                if (inRange && !BreaksShortBlock(bars, position, context))
                {
                    return position;
                }
            }
        }

        return evenCut;
    }

    private static bool BreaksShortBlock(List<int> bars, int position, SplitContext context) =>
        context.Settings.KeepRepeatBlocksWhole && IsInsideShortBlock(bars[position - 1], bars[position], context);

    private static int CutPriority(List<int> bars, int position, SplitContext context)
    {
        int previousBar = bars[position - 1];
        int bar = bars[position];
        if (BreaksShortBlock(bars, position, context))
        {
            return 0;
        }

        if (context.Boundaries.StartsSection(previousBar, bar))
        {
            return SectionPriority;
        }

        if (context.Boundaries.StartsRepeatBoundary(previousBar, bar))
        {
            return RepeatPriority;
        }

        int gridPosition = position - CutRules.PickupOffset(context.Analysis, bars[0]);
        return gridPosition % GridBars == 0 ? GridPriority : 0;
    }

    private static bool IsInsideShortBlock(int previousBar, int bar, SplitContext context)
    {
        var block = context.Boundaries.SharedRepeatBlock(previousBar, bar);
        return block != null && block.BarCount <= context.Settings.MaximumBarsPerPart;
    }

    private static BoundaryReason ReasonForPriority(List<int> bars, int position, SplitContext context, int priority)
    {
        if (priority == SectionPriority)
        {
            return context.Boundaries.SectionReason(bars[position]);
        }

        return priority == RepeatPriority ? BoundaryReason.Repeat : BoundaryReason.EveryN;
    }
}
