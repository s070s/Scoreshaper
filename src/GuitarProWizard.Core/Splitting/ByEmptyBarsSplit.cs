using GuitarProWizard.Core.Analysis;

namespace GuitarProWizard.Core.Splitting;

/// <summary>
/// Runs of at least N empty bars (analysis tracks) cut the song; the run itself is left out, except bars where an
/// output track still plays (they start the next part, so no music is lost).
/// Runs are found on all given bars, because "Trim empty bars" may already have dropped them from the kept bars.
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
        for (int position = 0; position < allBars.Count; position++)
        {
            bool runStarts = inLongRun[position] && (position == 0 || !inLongRun[position - 1]);
            if (runStarts)
            {
                current = CloseIfNotEmpty(parts, current);
            }

            bool leaveOut = inLongRun[position] && IsEmptyInOutput(context.Analysis, allBars[position]);
            if (leaveOut && current.Bars.Count == 0)
            {
                current.FollowsLeftOutBars = true;
            }

            if (!leaveOut && keptBars.Contains(allBars[position]))
            {
                current.Bars.Add(allBars[position]);
            }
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
            var positions = Enumerable.Range(0, allBars.Count).Where(position => block.Contains(allBars[position])).ToList();
            if (positions.All(position => IsEmptyInOutput(context.Analysis, allBars[position])))
            {
                continue;
            }

            positions.ForEach(position => inLongRun[position] = false);
        }
    }

    /// <summary>result[position] = the bar is part of a run of at least "Empty bars" empty bars.</summary>
    private static bool[] FindLongEmptyRuns(SplitContext context)
    {
        var allBars = context.AllBars;
        int runLength = Math.Max(1, context.Settings.EmptyBarsInRow);
        var inLongRun = new bool[allBars.Count];
        int position = 0;
        while (position < allBars.Count)
        {
            int runEnd = position;
            while (runEnd < allBars.Count && IsEmpty(context.Analysis, allBars[runEnd]))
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
