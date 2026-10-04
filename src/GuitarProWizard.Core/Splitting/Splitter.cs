using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Splitting;

/// <summary>
/// Spec 5.1 + 5.2. Entry point for splitting.
/// bars = source bar indexes left after "In the whole song" duplicate removal (increasing order).
/// Applies "Leave out empty bars" (analysis.EmptyInOutputTracks), the chosen method, then the shared rules
/// (min, max, snap, keep repeat blocks whole, shorter last part). Names each part after the section where
/// it starts, sets StartReason, PatternIds and PartNumber (1..n).
/// </summary>
public static class Splitter
{
    public static SplitResult Split(SongAnalysis analysis, IReadOnlyList<int> bars, SplitSettings settings)
    {
        CheckBarsAreInSong(analysis, bars);
        var result = new SplitResult();
        var context = new SplitContext
        {
            Analysis = analysis,
            Settings = settings,
            AllBars = bars,
            KeptBars = LeaveOutEmptyBars(analysis, bars, settings),
            Boundaries = new SplitBoundaries(analysis),
        };

        var parts = CreateMethod(settings.Method).FindParts(context);
        if (parts.Count == 0)
        {
            result.Warnings.Add("No bars left to split.");
            return result;
        }

        // "Whole song" is a plain conversion and "Every N beats" parts are already as short as asked, so the part rules
        // (minimum and maximum length, snapping) never change them.
        if (settings.Method is not (SplitMethod.WholeSong or SplitMethod.EveryNBeats))
        {
            parts = ApplyRules(parts, context, result.Warnings);
        }

        for (int index = 0; index < parts.Count; index++)
        {
            result.Parts.Add(CreatePlan(parts[index], index, context));
        }

        return result;
    }

    public static ISplitMethod CreateMethod(SplitMethod method) => method switch
    {
        SplitMethod.WholeSong => new WholeSongSplit(),
        SplitMethod.EveryNBars => new EveryNBarsSplit(),
        SplitMethod.BySections => new BySectionsSplit(),
        SplitMethod.ByRepeats => new ByRepeatsSplit(),
        SplitMethod.EqualParts => new EqualPartsSplit(),
        SplitMethod.ByEmptyBars => new ByEmptyBarsSplit(),
        SplitMethod.EveryNBeats => new EveryNBeatsSplit(),
        _ => throw new ArgumentOutOfRangeException(nameof(method), method, "Unknown split method."),
    };

    private static void CheckBarsAreInSong(SongAnalysis analysis, IReadOnlyList<int> bars)
    {
        foreach (int bar in bars)
        {
            if (bar < 0 || bar >= analysis.BarCount)
            {
                throw new ArgumentOutOfRangeException(nameof(bars), bar, "Bar index is outside the song.");
            }
        }
    }

    /// <summary>
    /// Only empty bars at the start and end are left out (empty = empty in all output tracks). Silent bars in the
    /// middle stay, so backing tracks and per-track files keep the song's timing.
    /// </summary>
    private static List<int> LeaveOutEmptyBars(SongAnalysis analysis, IReadOnlyList<int> bars, SplitSettings settings)
    {
        if (!settings.LeaveOutEmptyBars)
        {
            return [.. bars];
        }

        bool[] emptyInOutput = analysis.EmptyInOutputTracks;
        bool IsEmpty(int bar) => bar < emptyInOutput.Length && emptyInOutput[bar];
        int first = 0;
        while (first < bars.Count && IsEmpty(bars[first]))
        {
            first++;
        }

        int last = bars.Count - 1;
        while (last >= first && IsEmpty(bars[last]))
        {
            last--;
        }

        return bars.Skip(first).Take(last - first + 1).ToList();
    }

    private static List<PartDraft> ApplyRules(List<PartDraft> parts, SplitContext context, List<string> warnings)
    {
        SplitRules.KeepRepeatBlocksWhole(parts, context, warnings);
        SplitRules.JoinShortParts(parts, context.Settings);
        return SplitRules.CutLongParts(parts, context, warnings);
    }

    private static PartPlan CreatePlan(PartDraft part, int index, SplitContext context)
    {
        return new PartPlan
        {
            PartNumber = index + 1,
            Bars = part.Bars,
            SectionName = context.Boundaries.SectionNameOf(part.Bars[0]),
            StartReason = index == 0 ? BoundaryReason.SongStart : part.StartReason,
            PatternIds = FindPatternIds(part.Bars, context.Analysis.Patterns),
        };
    }

    /// <summary>Pattern IDs that start inside the part, in the order they appear in the part (first = main).</summary>
    private static List<string> FindPatternIds(List<int> bars, List<PatternOccurrence> patterns)
    {
        var positionByBar = new Dictionary<int, int>();
        for (int position = 0; position < bars.Count; position++)
        {
            positionByBar[bars[position]] = position;
        }

        return patterns
            .Where(pattern => positionByBar.ContainsKey(pattern.StartBar))
            .OrderBy(pattern => positionByBar[pattern.StartBar])
            .Select(pattern => pattern.PatternId)
            .Distinct()
            .ToList();
    }
}
