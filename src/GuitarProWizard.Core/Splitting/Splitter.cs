using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Splitting;

/// <summary>
/// Spec 5.1 + 5.2. Entry point for splitting.
/// bars = source bar indexes left after "Whole song" duplicate removal (increasing order).
/// Applies "Trim empty bars" (analysis.EmptyInOutputTracks), the chosen method, then the shared rules
/// (min, max, keep repeat blocks whole, shorter last part). Names each part after the markers of the song that
/// are active in it, sets StartReason, PatternIds and PartNumber (1..n), and adds a note when a method found nothing to cut at.
/// </summary>
public static class Splitter
{
    private const int NamesShownInPartName = 2;

    /// <summary>The start of the note for a song whose empty bars cut nothing, because they open or close it.</summary>
    public const string EmptyBarsOnlyAtEdges = "Empty bars were found only at the start or end";

    /// <summary>The note of a track for which the split finds no bar; the planner replaces it when repeats took the bars.</summary>
    public const string NoNotesNote = "This track has no notes in this song.";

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
        context = WithTrimmedRepeatsWhole(context);

        var parts = CreateMethod(settings.Method).FindParts(context);
        if (parts.Count == 0)
        {
            result.Warnings.Add(NoNotesNote);
            return result;
        }

        // "Whole song" is a plain conversion and "Every N beats" parts are already as short as asked, so the part rules
        // (minimum and maximum length) never change them.
        int partsFromMethod = parts.Count;
        if (SettingRules.UsesPartRules(settings.Method))
        {
            parts = ApplyRules(parts, context, result.Warnings);
            AddNothingFoundNote(context, partsFromMethod, parts.Count, result.Warnings);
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

    /// <summary>A repeat that plays somewhere inside is not trimmed in the middle, which would take its signs and silent bars away.</summary>
    private static SplitContext WithTrimmedRepeatsWhole(SplitContext context)
    {
        var bars = context.AllBars;
        var kept = context.KeptBars;
        if (kept.Count == 0 || kept.Count == bars.Count)
        {
            return context;
        }

        var positions = Enumerable.Range(0, bars.Count).ToList();
        int first = positions.Find(position => bars[position] == kept[0]);
        int last = positions.FindLast(position => bars[position] == kept[^1]);
        foreach (var block in context.Analysis.RepeatBlocks.Where(block => SplitRules.IsKeptWhole(block, context)))
        {
            if (block.Contains(kept[0]))
            {
                first = positions.Find(position => block.Contains(bars[position]));
            }

            if (block.Contains(kept[^1]))
            {
                last = positions.FindLast(position => block.Contains(bars[position]));
            }
        }

        return new SplitContext
        {
            Analysis = context.Analysis,
            Settings = context.Settings,
            AllBars = bars,
            KeptBars = bars.Skip(first).Take(last - first + 1).ToList(),
            Boundaries = context.Boundaries,
        };
    }

    private static List<PartDraft> ApplyRules(List<PartDraft> parts, SplitContext context, List<string> warnings)
    {
        var movedBlocks = SplitRules.KeepRepeatBlocksWhole(parts, context, warnings);
        SplitRules.JoinShortParts(parts, context.Settings);
        // Equal parts keeps the number asked for: a part that grew to hold a repeat is not cut again.
        var finalParts = context.Settings.Method == SplitMethod.EqualParts ? parts : SplitRules.CutLongParts(parts, context, warnings);
        SplitRules.AddMovedCutNotes(movedBlocks, finalParts, context, warnings);
        return finalParts;
    }

    /// <summary>
    /// One note per song when a method found nothing to cut at, so a cut made only by the length limit (or no cut at
    /// all) is not taken for the song's own structure; "Equal parts" says when the song is too short for its parts.
    /// </summary>
    private static void AddNothingFoundNote(SplitContext context, int partsFromMethod, int finalPartCount, List<string> warnings)
    {
        var settings = context.Settings;
        if (settings.Method == SplitMethod.EqualParts)
        {
            AddTooShortNote(context, finalPartCount, warnings);
            return;
        }

        string? nothingFound = settings.Method switch
        {
            SplitMethod.ByRepeats => "No repeat signs found",
            SplitMethod.ByEmptyBars when settings.EmptyBarsInRow == 1 => "No empty bar found",
            SplitMethod.ByEmptyBars => $"No stretch of {settings.EmptyBarsInRow} empty bars found",
            SplitMethod.BySections => "No section changes found",
            _ => null,
        };
        if (nothingFound == null || partsFromMethod > 1)
        {
            return;
        }

        if (settings.Method == SplitMethod.ByRepeats)
        {
            // "Between repeat signs" on a song that is one repeated block: one part is what was asked for.
            if (IsOneRepeatedBlock(context))
            {
                return;
            }

            if (HasStartSignWithoutBlock(context))
            {
                nothingFound = "The repeat start has no repeat end";
            }
        }

        if (settings.Method == SplitMethod.ByEmptyBars && ByEmptyBarsSplit.HasLongEmptyRun(context))
        {
            nothingFound = EmptyBarsOnlyAtEdges;
        }

        warnings.Add(finalPartCount > 1
            ? $"{nothingFound}: cut by the {Math.Max(1, settings.MaximumBarsPerPart)}-bar limit."
            : $"{nothingFound}: the song stays in one part.");
    }

    private static bool IsOneRepeatedBlock(SplitContext context) =>
        context.KeptBars.Count > 0 && context.Boundaries.SharedRepeatBlock(context.KeptBars[0], context.KeptBars[^1]) != null;

    private static bool HasStartSignWithoutBlock(SplitContext context) =>
        context.Analysis.RepeatBlocks.Count == 0 && context.KeptBars.Any(bar => context.Analysis.Bars[bar].IsRepeatStart);

    private static void AddTooShortNote(SplitContext context, int finalPartCount, List<string> warnings)
    {
        int requestedParts = context.Settings.NumberOfParts;
        int shortest = SplitRules.ShortestPart(context.Settings);
        if (finalPartCount >= requestedParts || context.KeptBars.Count >= requestedParts * shortest)
        {
            return;
        }

        string barWord = shortest == 1 ? "bar" : "bars";
        // No count is named: repeats and silent parts are taken out after this note is written.
        warnings.Add($"This song is too short for {requestedParts} parts of at least {shortest} {barWord}, so fewer parts were made.");
    }

    private static PartPlan CreatePlan(PartDraft part, int index, SplitContext context)
    {
        return new PartPlan
        {
            PartNumber = index + 1,
            Bars = part.Bars,
            SectionName = NameOfPart(part.Bars, context),
            StartReason = index == 0 ? BoundaryReason.SongStart : part.StartReason,
            StartsWithPickup = StartsWithCountedPickup(part.Bars, context),
            PatternIds = FindPatternIds(part.Bars, context.Analysis.Patterns),
        };
    }

    /// <summary>"Every N bars" counts the song's short first bar together with the next bar.</summary>
    private static bool StartsWithCountedPickup(List<int> bars, SplitContext context) =>
        context.Settings.Method == SplitMethod.EveryNBars && bars.Count > 1 && CutRules.PickupOffset(context.Analysis, bars[0]) == 1;

    /// <summary>
    /// The markers active in the part: "Intro", or "Intro + Verse" when the part crosses sections. "" when the song has
    /// no marker there (a name is never invented) and for a whole song, which is not one section. "By sections" also
    /// names the sections it found from the music, because they are its parts.
    /// </summary>
    private static string NameOfPart(List<int> bars, SplitContext context)
    {
        if (context.Settings.Method == SplitMethod.WholeSong)
        {
            return "";
        }

        bool markersOnly = context.Settings.Method != SplitMethod.BySections;
        var names = context.Boundaries.SectionNamesIn(bars, markersOnly);
        if (names.Count <= NamesShownInPartName)
        {
            return string.Join(" + ", names);
        }

        return string.Join(" + ", names.Take(NamesShownInPartName)) + $" + {names.Count - NamesShownInPartName} more";
    }

    /// <summary>
    /// Pattern IDs that start inside the part, in the order they appear in the part (first = main). When none does, the part lies inside a longer
    /// repeat: the one that covers its first bar.
    /// </summary>
    private static List<string> FindPatternIds(List<int> bars, List<PatternOccurrence> patterns)
    {
        var positionByBar = new Dictionary<int, int>();
        for (int position = 0; position < bars.Count; position++)
        {
            positionByBar[bars[position]] = position;
        }

        var startingHere = patterns
            .Where(pattern => positionByBar.ContainsKey(pattern.StartBar))
            .OrderBy(pattern => positionByBar[pattern.StartBar])
            .Select(pattern => pattern.PatternId)
            .Distinct()
            .ToList();
        if (startingHere.Count > 0)
        {
            return startingHere;
        }

        return patterns
            .Where(pattern => pattern.StartBar <= bars[0] && bars[0] < pattern.StartBar + pattern.BarCount)
            .Select(pattern => pattern.PatternId)
            .Take(1)
            .ToList();
    }
}
