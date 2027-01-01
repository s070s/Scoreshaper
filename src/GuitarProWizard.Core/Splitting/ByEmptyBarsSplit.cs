using GuitarProWizard.Core.Analysis;

namespace GuitarProWizard.Core.Splitting;

/// <summary>
/// Runs of at least N empty bars (analysis tracks) cut the song; the run itself is left out, except bars where an
/// output track still plays (they start the next part, so no music is lost).
/// Runs are found on all bars of the song, because "Trim empty bars" and left-out repeats may already have dropped bars from the given ones:
/// bars that are apart in the song are no neighbours here.
/// </summary>
public sealed class ByEmptyBarsSplit : ISplitMethod
{
    public List<PartDraft> FindParts(SplitContext context)
    {
        var allBars = context.AllBars;
        bool[] inLongRun = FindLongEmptyRuns(context);
        LeaveRepeatsWhole(context, inLongRun);
        var keptBars = context.KeptBars.ToHashSet();
        var parts = new List<PartDraft>();
        var current = new PartDraft([], BoundaryReason.SongStart);
        int previousBar = -1;
        foreach (int bar in allBars)
        {
            // A silence that begins in bars the repeats took out cuts here as well.
            var sincePrevious = Enumerable.Range(previousBar + 1, bar - previousBar);
            if (sincePrevious.Any(songBar => inLongRun[songBar] && (songBar == 0 || !inLongRun[songBar - 1])))
            {
                current = CloseIfNotEmpty(parts, current);
            }

            bool leaveOut = inLongRun[bar] && IsEmptyInOutput(context.Analysis, bar);
            bool isSilenceLeftOut = leaveOut || sincePrevious.SkipLast(1).Any(songBar => inLongRun[songBar]);
            if (isSilenceLeftOut && current.Bars.Count == 0)
            {
                current.FollowsLeftOutBars = true;
            }

            if (!leaveOut && keptBars.Contains(bar))
            {
                current.Bars.Add(bar);
            }

            previousBar = bar;
        }

        CloseIfNotEmpty(parts, current);
        return parts;
    }

    /// <summary>Adds the part when it has bars and returns a fresh part that starts after empty bars.</summary>
    private static PartDraft CloseIfNotEmpty(List<PartDraft> parts, PartDraft current)
    {
        if (current.Bars.Count == 0)
        {
            return current;
        }

        parts.Add(current);
        return new PartDraft([], BoundaryReason.EmptyBars);
    }

    /// <summary>True when the song has a run of empty bars that is long enough, wherever it stands.</summary>
    public static bool HasLongEmptyRun(SplitContext context) => FindLongEmptyRuns(context).Any(inRun => inRun);

    // A silent stretch inside a repeat that plays is no place to cut and stays in: its signs hold the music together.
    private static void LeaveRepeatsWhole(SplitContext context, bool[] inLongRun)
    {
        var allBars = context.AllBars;
        foreach (var block in context.Analysis.RepeatBlocks.Where(block => SplitRules.IsKeptWhole(block, context)))
        {
            if (allBars.Where(block.Contains).All(bar => IsEmptyInOutput(context.Analysis, bar)))
            {
                continue;
            }

            for (int bar = block.StartBar; bar <= block.EndBar && bar < inLongRun.Length; bar++)
            {
                inLongRun[bar] = false;
            }
        }
    }

    /// <summary>result[bar] = the bar of the song is part of a run of at least "Empty bars" empty bars.</summary>
    private static bool[] FindLongEmptyRuns(SplitContext context)
    {
        int barCount = context.Analysis.BarCount;
        int runLength = Math.Max(1, context.Settings.EmptyBarsInRow);
        var inLongRun = new bool[barCount];
        int position = 0;
        while (position < barCount)
        {
            int runEnd = position;
            while (runEnd < barCount && IsEmpty(context.Analysis, runEnd))
            {
                runEnd++;
            }

            bool isLongRun = runEnd - position >= runLength;
            for (int marked = position; isLongRun && marked < runEnd; marked++)
            {
                inLongRun[marked] = true;
            }

            position = Math.Max(runEnd, position + 1);
        }

        return inLongRun;
    }

    private static bool IsEmpty(SongAnalysis analysis, int bar) =>
        bar < analysis.EmptyBars.Length && analysis.EmptyBars[bar];

    private static bool IsEmptyInOutput(SongAnalysis analysis, int bar) =>
        bar < analysis.EmptyInOutputTracks.Length && analysis.EmptyInOutputTracks[bar];
}
