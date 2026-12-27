using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Splitting;

/// <summary>Shared rules from spec 5.2: keep repeat blocks whole, minimum and maximum bars per part.</summary>
public static class SplitRules
{
    private const int SectionPriority = 3;
    private const int RepeatPriority = 2;
    private const int GridPriority = 1;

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
    /// Never cut inside a repeat block, unless it is longer than the maximum (then warn). Returns the blocks whose cut
    /// was moved, so their note can name the part's final length once every rule has run.
    /// </summary>
    public static List<RepeatBlock> KeepRepeatBlocksWhole(List<PartDraft> parts, SplitContext context, List<string> warnings)
    {
        var movedBlocks = new List<RepeatBlock>();
        if (!context.Settings.KeepRepeatBlocksWhole)
        {
            return movedBlocks;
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
            if (!movedBlocks.Contains(block))
            {
                movedBlocks.Add(block);
            }

            if (previous.Bars.Count > 0)
            {
                index++;
                continue;
            }

            // The whole previous part was inside the block, so the current part takes over its start.
            current.StartReason = previous.StartReason;
            current.FollowsLeftOutBars = previous.FollowsLeftOutBars;
            parts.RemoveAt(index - 1);
            index = Math.Max(1, index - 1);
        }

        return movedBlocks;
    }

    /// <summary>
    /// "Shortest part", except that "Every N bars" never uses more than N: the rule is there to remove accidental
    /// crumbs, not to undo parts of the length that was asked for.
    /// </summary>
    public static int ShortestPart(SplitSettings settings)
    {
        int shortest = Math.Max(1, settings.MinimumBarsPerPart);
        return settings.Method == SplitMethod.EveryNBars ? Math.Min(shortest, Math.Max(1, settings.BarsPerPart)) : shortest;
    }

    /// <summary>
    /// "Every N bars" and "Equal parts" promise part lengths, so each cut that "Keep repeats whole" moved is said on
    /// the song, once per block (the other methods cut at the song's own structure anyway). No length is named:
    /// repeats are taken out of the parts after this note is written.
    /// </summary>
    public static void AddMovedCutNotes(List<RepeatBlock> movedBlocks, List<PartDraft> finalParts, SplitContext context, List<string> warnings)
    {
        if (context.Settings.Method is not (SplitMethod.EveryNBars or SplitMethod.EqualParts))
        {
            return;
        }

        foreach (var block in movedBlocks)
        {
            if (!finalParts.Any(candidate => candidate.Bars.Contains(block.StartBar)))
            {
                continue;
            }

            string note = $"Bars {block.StartBar + 1}-{block.EndBar + 1} were kept together (between repeat signs), so the cut was moved.";
            if (!warnings.Contains(note))
            {
                warnings.Add(note);
            }
        }
    }

    /// <summary>
    /// "Longest part", except that "Every N bars" never cuts a part it just made: N bars (and the pickup bar counted
    /// with the first part) are what was asked for. "Equal parts" is never cut again; its limit, at least a part's own
    /// length (kept bars divided by the number of parts, rounded up), says which repeat is too long to keep whole.
    /// </summary>
    public static int LongestPart(SplitContext context, int pickupOffset)
    {
        var settings = context.Settings;
        int longest = Math.Max(1, settings.MaximumBarsPerPart);
        return settings.Method switch
        {
            SplitMethod.EveryNBars => Math.Max(longest, Math.Max(1, settings.BarsPerPart) + pickupOffset),
            SplitMethod.EqualParts => Math.Max(longest, EqualPartLength(context)),
            _ => longest,
        };
    }

    private static int EqualPartLength(SplitContext context)
    {
        int partCount = Math.Max(1, context.Settings.NumberOfParts);
        return (context.KeptBars.Count + partCount - 1) / partCount;
    }

    /// <summary>
    /// A short part joins the previous part (the first joins the next); a short last part stays when allowed. It only joins a part
    /// it touches: across bars that were left out the music would run on as if nothing were between.
    /// </summary>
    public static void JoinShortParts(List<PartDraft> parts, SplitSettings settings)
    {
        int minimum = ShortestPart(settings);
        int index = 0;
        while (index < parts.Count && parts.Count > 1)
        {
            var part = parts[index];
            bool isLast = index == parts.Count - 1;
            bool keep = part.Bars.Count >= minimum || (isLast && settings.AllowShorterLastPart);
            bool touchesPrevious = index > 0 && !part.FollowsLeftOutBars;
            bool touchesNext = !isLast && !parts[index + 1].FollowsLeftOutBars;
            if (keep || (!touchesPrevious && !touchesNext))
            {
                index++;
                continue;
            }

            if (!touchesPrevious)
            {
                var next = parts[index + 1];
                next.Bars.InsertRange(0, part.Bars);
                next.StartReason = part.StartReason;
                next.FollowsLeftOutBars = part.FollowsLeftOutBars;
                parts.RemoveAt(index);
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
        var result = new List<PartDraft>();
        foreach (var part in parts)
        {
            var remaining = part;
            int maximum = LongestPart(context, CutRules.PickupOffset(context.Analysis, remaining.Bars[0]));
            while (remaining.Bars.Count > maximum)
            {
                var cut = FindBestCutInside(remaining.Bars, context, maximum);
                WarnIfRepeatBlockIsCut(remaining.Bars, cut.Position, context, warnings);
                result.Add(new PartDraft(remaining.Bars.GetRange(0, cut.Position), remaining.StartReason));
                remaining = new PartDraft(remaining.Bars.GetRange(cut.Position, remaining.Bars.Count - cut.Position), cut.Reason);
                maximum = LongestPart(context, CutRules.PickupOffset(context.Analysis, remaining.Bars[0]));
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

    private static bool IsTooLong(RepeatBlock block, SplitContext context) => block.BarCount > LongestPart(context, 0);

    /// <summary>
    /// True when "Keep repeats whole" keeps this repeat in one part. A repeat that is longer than a part may be is cut anyway; a whole song has no
    /// such limit.
    /// </summary>
    public static bool IsKeptWhole(RepeatBlock block, SplitContext context) =>
        context.Settings.KeepRepeatBlocksWhole && (context.Settings.Method == SplitMethod.WholeSong || !IsTooLong(block, context));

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
        // The real limit, not the Longest part setting: "Every N bars" and "Equal parts" never cut a part they just made.
        string warning = $"Bars {block.StartBar + 1}-{block.EndBar + 1} (between repeat signs) were cut, because a part may have at "
            + $"most {Counts.Of(LongestPart(context, 0), "bar")}.";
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
        int minimum = Math.Min(ShortestPart(context.Settings), maximum);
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

        int gridPosition = position - GridStart(bars, position, context);
        return gridPosition % CutRules.GridBars == 0 && LeavesNoCrumb(bars.Count, position, context) ? GridPriority : 0;
    }

    /// <summary>The 4-bar groups are counted from the last section that starts inside the part before the cut, else from its first full bar.</summary>
    private static int GridStart(List<int> bars, int position, SplitContext context)
    {
        for (int start = position - 1; start > 0; start--)
        {
            if (context.Boundaries.StartsSection(bars[start - 1], bars[start]))
            {
                return start;
            }
        }

        return CutRules.PickupOffset(context.Analysis, bars[0]);
    }

    /// <summary>False when a cut here would leave a rest that cannot be cut within both limits, although the whole stretch can.</summary>
    private static bool LeavesNoCrumb(int length, int position, SplitContext context)
    {
        int maximum = LongestPart(context, 0);
        int minimum = Math.Min(ShortestPart(context.Settings), maximum);
        return CutRules.CanBeCut(length - position, minimum, maximum) || !CutRules.CanBeCut(length, minimum, maximum);
    }

    private static bool IsInsideShortBlock(int previousBar, int bar, SplitContext context)
    {
        var block = context.Boundaries.SharedRepeatBlock(previousBar, bar);
        return block != null && block.BarCount <= LongestPart(context, 0);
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
