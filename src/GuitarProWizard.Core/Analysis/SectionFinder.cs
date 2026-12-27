using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Analysis;

/// <summary>
/// Spec 5.3. Needs analysis.Bars, EmptyBars, RepeatBlocks, Patterns and Comparer filled in.
/// Returns sections covering every bar 0..BarCount-1 in order, named per 5.3 step 4.
/// </summary>
public static class SectionFinder
{
    private const int StrongBoundaryPoints = 3;
    private const int MediumBoundaryPoints = 2;
    private const int GridPoints = 1;
    // Without any sign a section is this long: the 4-bar count alone says nothing about where one ends.
    private const int BarsWithoutASign = 16;
    private const string SectionNamePrefix = "Section ";
    private const int LettersInAlphabet = 26;

    /// <summary>Where a section starts; MarkerName is null when the name comes from the music.</summary>
    private sealed record SectionStart(int Bar, BoundaryReason Reason, string? MarkerName);

    /// <summary>Sections that share a letter because they hold the same music.</summary>
    private sealed class LetterGroup
    {
        public required string Letter { get; init; }
        public required List<int> FirstBars { get; init; }
        public int Count { get; set; } = 1;
    }

    public static List<Section> Find(SongAnalysis analysis, SplitSettings split, MatchSettings match)
    {
        if (analysis.BarCount == 0)
        {
            return [];
        }

        var starts = new List<SectionStart>();
        if (!split.UseSectionMarkers && !split.FindSectionsFromMusic)
        {
            starts.Add(new SectionStart(0, BoundaryReason.SongStart, null));
            return NameSections(analysis, starts);
        }

        var markerStarts = FindMarkerStarts(analysis, split);
        foreach (var markerStart in markerStarts)
        {
            starts.Add(markerStart);
            int stretchEnd = NextStartBar(markerStarts, markerStart.Bar, analysis.BarCount);
            if (split.FindSectionsFromMusic && IsSearched(markerStart, stretchEnd, split.MaximumBarsPerPart))
            {
                AddMusicStarts(analysis, split, match, markerStart.Bar, stretchEnd, starts);
            }
        }

        return NameSections(analysis, starts);
    }

    /// <summary>
    /// A stretch that starts with a named marker is the song's own section. After a marker without a name only a stretch longer than
    /// Longest part is searched.
    /// </summary>
    private static bool IsSearched(SectionStart start, int stretchEnd, int maximum)
    {
        if (start.Reason != BoundaryReason.Marker)
        {
            return true;
        }

        return string.IsNullOrWhiteSpace(start.MarkerName) && stretchEnd - start.Bar > maximum;
    }

    /// <summary>Bar 0 plus every bar with a section marker (when markers are used).</summary>
    private static List<SectionStart> FindMarkerStarts(SongAnalysis analysis, SplitSettings split)
    {
        var starts = new List<SectionStart>();
        foreach (var bar in analysis.Bars)
        {
            bool hasMarker = split.UseSectionMarkers && bar.Marker != null;
            if (hasMarker)
            {
                starts.Add(new SectionStart(bar.Index, BoundaryReason.Marker, bar.Marker));
                continue;
            }

            if (bar.Index == 0)
            {
                starts.Add(new SectionStart(0, BoundaryReason.SongStart, null));
            }
        }

        return starts;
    }

    private static int NextStartBar(List<SectionStart> starts, int startBar, int barCount)
    {
        foreach (var start in starts)
        {
            if (start.Bar > startBar)
            {
                return start.Bar;
            }
        }

        return barCount;
    }

    /// <summary>Walks one stretch without markers and adds the best-scoring boundaries (5.3 steps 2-3).</summary>
    private static void AddMusicStarts(
        SongAnalysis analysis, SplitSettings split, MatchSettings match, int stretchStart, int stretchEnd,
        List<SectionStart> starts)
    {
        int minimum = Math.Max(1, split.MinimumBarsPerPart);
        int maximum = Math.Max(minimum, split.MaximumBarsPerPart);
        int lastBoundary = stretchStart;
        while (stretchEnd - lastBoundary > minimum)
        {
            var (best, bestScore) = FindBestCandidate(analysis, match, lastBoundary, stretchEnd, minimum, maximum);
            // A place that is only on the grid is no sign. A shortest part above the usual length leaves the grid in charge.
            if (bestScore <= GridPoints && minimum <= BarsWithoutASign)
            {
                if (IsShortEnoughWithoutASign(analysis, lastBoundary, stretchEnd, maximum))
                {
                    return;
                }

                best = FindPlainCut(analysis, lastBoundary, stretchEnd, minimum, maximum) ?? best;
            }

            bool mustCut = stretchEnd - lastBoundary > maximum;
            if (best == null && !mustCut)
            {
                return;
            }

            int evenCut = CutRules.EvenCutLength(stretchEnd - lastBoundary, minimum, maximum);
            best ??= new SectionStart(lastBoundary + evenCut, BoundaryReason.Maximum, null);
            starts.Add(best);
            AddWrittenSignStarts(analysis, match, lastBoundary, best.Bar, minimum, starts);
            lastBoundary = best.Bar;
        }
    }

    private static bool IsShortEnoughWithoutASign(SongAnalysis analysis, int lastBoundary, int stretchEnd, int maximum)
    {
        int pickup = CutRules.PickupOffset(analysis, lastBoundary);
        return stretchEnd - lastBoundary <= Math.Min(BarsWithoutASign, maximum) + pickup;
    }

    /// <summary>
    /// The cut where the music gives no sign: after the longest count of whole 4-bar groups, up to 16, that leaves a rest which can
    /// still be cut. Null when no such count lies between the shortest and the longest part.
    /// </summary>
    private static SectionStart? FindPlainCut(SongAnalysis analysis, int lastBoundary, int stretchEnd, int minimum, int maximum)
    {
        int longest = Math.Min(BarsWithoutASign, maximum);
        int gridStart = lastBoundary + CutRules.PickupOffset(analysis, lastBoundary);
        bool canBeCut = CutRules.CanBeCut(stretchEnd - lastBoundary, minimum, maximum);
        for (int bars = longest - longest % CutRules.GridBars; bars >= minimum; bars -= CutRules.GridBars)
        {
            int rest = stretchEnd - gridStart - bars;
            if (rest >= minimum && (!canBeCut || CutRules.CanBeCut(rest, minimum, maximum)))
            {
                return new SectionStart(gridStart + bars, BoundaryReason.EveryN, null);
            }
        }

        return null;
    }

    /// <summary>
    /// The second look into a stretch the search jumped over: the strongest written sign that leaves the shortest part on both
    /// sides starts a section too, and the pieces on its two sides are looked at in the same way.
    /// </summary>
    private static void AddWrittenSignStarts(
        SongAnalysis analysis, MatchSettings match, int from, int to, int minimum, List<SectionStart> starts)
    {
        int best = -1;
        int bestScore = 0;
        for (int candidate = from + minimum; candidate <= to - minimum; candidate++)
        {
            int score = WrittenSignScore(analysis, candidate);
            if (score > bestScore && !IsSilent(analysis, from, candidate) && !IsSilent(analysis, candidate, to))
            {
                best = candidate;
                bestScore = score;
            }
        }

        if (best < 0)
        {
            return;
        }

        starts.Add(new SectionStart(best, ReasonFor(analysis, match, best), null));
        AddWrittenSignStarts(analysis, match, from, best, minimum, starts);
        AddWrittenSignStarts(analysis, match, best, to, minimum, starts);
    }

    /// <summary>True when no bar from "from" up to "to" has music: such a stretch gets no section of its own in the second look.</summary>
    private static bool IsSilent(SongAnalysis analysis, int from, int to) =>
        Enumerable.Range(from, to - from).All(bar => bar < analysis.EmptyBars.Length && analysis.EmptyBars[bar]);

    /// <summary>Points for what the writer drew or left silent: repeat edge, double bar line, key change, edge of a silence.</summary>
    private static int WrittenSignScore(SongAnalysis analysis, int candidate)
    {
        var bar = analysis.Bars[candidate];
        int score = 0;
        score += IsRepeatEdge(analysis, candidate) ? StrongBoundaryPoints : 0;
        score += bar.IsDoubleBar ? StrongBoundaryPoints : 0;
        score += bar.KeyChange ? StrongBoundaryPoints : 0;
        score += IsEmptyRunEdge(analysis, candidate) ? StrongBoundaryPoints : 0;
        return score;
    }

    /// <summary>Highest score between minimum and maximum length (tie → earliest); the rest keeps at least the minimum.</summary>
    private static (SectionStart? Start, int Score) FindBestCandidate(
        SongAnalysis analysis, MatchSettings match, int lastBoundary, int stretchEnd, int minimum, int maximum)
    {
        int firstCandidate = lastBoundary + minimum;
        int lastCandidate = Math.Min(lastBoundary + maximum, stretchEnd - minimum);
        SectionStart? best = null;
        int bestScore = 0;
        for (int candidate = firstCandidate; candidate <= lastCandidate; candidate++)
        {
            int score = ScoreCandidate(analysis, match, candidate, lastBoundary);
            // A place that is only on the grid does not count when it would leave a rest that cannot be cut.
            bool leavesCrumb = score == GridPoints && !CutRules.CanBeCut(stretchEnd - candidate, minimum, maximum)
                && CutRules.CanBeCut(stretchEnd - lastBoundary, minimum, maximum);
            if (score <= bestScore || leavesCrumb)
            {
                continue;
            }

            bestScore = score;
            best = new SectionStart(candidate, ReasonFor(analysis, match, candidate), null);
        }

        return (best, bestScore);
    }

    /// <summary>Points for a boundary before bar "candidate" (5.3 step 2).</summary>
    private static int ScoreCandidate(SongAnalysis analysis, MatchSettings match, int candidate, int lastBoundary)
    {
        var bar = analysis.Bars[candidate];
        int score = WrittenSignScore(analysis, candidate);
        score += bar.TimeChange ? StrongBoundaryPoints : 0;
        score += bar.TempoChange ? MediumBoundaryPoints : 0;
        score += bar.ReturnAfterOddBar ? MediumBoundaryPoints : 0;
        score += StartsPattern(analysis, match, candidate) ? MediumBoundaryPoints : 0;
        int gridStart = lastBoundary + CutRules.PickupOffset(analysis, lastBoundary);
        score += (candidate - gridStart) % CutRules.GridBars == 0 ? GridPoints : 0;
        return score;
    }

    private static BoundaryReason ReasonFor(SongAnalysis analysis, MatchSettings match, int candidate)
    {
        if (IsRepeatEdge(analysis, candidate))
        {
            return BoundaryReason.Repeat;
        }

        if (IsEmptyRunEdge(analysis, candidate))
        {
            return BoundaryReason.EmptyBars;
        }

        var bar = analysis.Bars[candidate];
        bool musicChange = bar.IsDoubleBar || bar.KeyChange || bar.TimeChange || bar.TempoChange || bar.ReturnAfterOddBar;
        return musicChange || StartsPattern(analysis, match, candidate) ? BoundaryReason.Music : BoundaryReason.EveryN;
    }

    private static bool IsRepeatEdge(SongAnalysis analysis, int candidate)
    {
        // A repeat end followed by the next ending ("1." then "2.") is still inside the repeated block.
        var bar = analysis.Bars[candidate];
        bool afterRepeatEnd = analysis.Bars[candidate - 1].IsRepeatEnd && bar.AlternateEndings == 0;
        if (bar.IsRepeatStart || afterRepeatEnd)
        {
            return true;
        }

        return analysis.RepeatBlocks.Any(block => block.StartBar == candidate || block.EndBar == candidate - 1);
    }

    private static bool IsEmptyRunEdge(SongAnalysis analysis, int candidate)
    {
        bool[] emptyBars = analysis.EmptyBars;
        if (candidate >= emptyBars.Length)
        {
            return false;
        }

        if (emptyBars[candidate] == emptyBars[candidate - 1])
        {
            return false;
        }

        // A short break belongs to the section before it: the new one starts where the music comes back.
        return !emptyBars[candidate] || IsLongSilence(emptyBars, candidate);
    }

    /// <summary>True when the silence that begins at this bar lasts a whole count of bars.</summary>
    private static bool IsLongSilence(bool[] emptyBars, int firstBar) =>
        firstBar + CutRules.GridBars <= emptyBars.Length && Enumerable.Range(firstBar, CutRules.GridBars).All(bar => emptyBars[bar]);

    private static bool StartsPattern(SongAnalysis analysis, MatchSettings match, int candidate) =>
        analysis.Patterns.Any(pattern => pattern.StartBar == candidate && pattern.BarCount >= match.MinimumPatternBars);

    /// <summary>Marker text, else "Section A", "Section B"…; same music shares a letter: "Section A 2" (5.3 step 4).</summary>
    private static List<Section> NameSections(SongAnalysis analysis, List<SectionStart> starts)
    {
        var sortedStarts = starts.OrderBy(start => start.Bar).ToList();
        var sections = new List<Section>();
        var letterGroups = new List<LetterGroup>();
        var takenLetters = LettersTheSongUses(analysis, sortedStarts);
        for (int index = 0; index < sortedStarts.Count; index++)
        {
            var start = sortedStarts[index];
            int endBar = index + 1 < sortedStarts.Count ? sortedStarts[index + 1].Bar - 1 : analysis.BarCount - 1;
            // A mark without a name is a place where a section starts, not a name of the song.
            bool hasText = !string.IsNullOrWhiteSpace(start.MarkerName);
            string name = hasText ? start.MarkerName! : NameFromMusic(analysis, letterGroups, takenLetters, start.Bar, endBar);
            sections.Add(new Section(start.Bar, endBar, name, start.Reason, start.Reason == BoundaryReason.Marker && !hasText));
        }

        return sections;
    }

    /// <summary>The letters the names and the letter boxes of the song's own marks use.</summary>
    private static HashSet<string> LettersTheSongUses(SongAnalysis analysis, List<SectionStart> starts) =>
        starts.Where(start => start.MarkerName != null)
            .SelectMany(start => new[] { start.MarkerName, analysis.Bars[start.Bar].MarkerLetter })
            .Select(SectionLetterNames.LetterIn)
            .Where(letter => letter.Length > 0)
            .ToHashSet();

    private static string NameFromMusic(SongAnalysis analysis, List<LetterGroup> letterGroups, HashSet<string> takenLetters, int startBar, int endBar)
    {
        var bars = Enumerable.Range(startBar, endBar - startBar + 1).ToList();
        foreach (var group in letterGroups)
        {
            if (!analysis.Comparer.SameMusic(group.FirstBars, bars))
            {
                continue;
            }

            group.Count++;
            return SectionNamePrefix + group.Letter + " " + group.Count;
        }

        var newGroup = new LetterGroup { Letter = NextLetter(letterGroups, takenLetters), FirstBars = bars };
        letterGroups.Add(newGroup);
        return SectionNamePrefix + newGroup.Letter;
    }

    /// <summary>The first letter that neither the song itself nor an earlier group of made-up names uses.</summary>
    private static string NextLetter(List<LetterGroup> letterGroups, HashSet<string> takenLetters)
    {
        int place = 0;
        while (takenLetters.Contains(LetterFor(place)) || letterGroups.Any(group => group.Letter == LetterFor(place)))
        {
            place++;
        }

        return LetterFor(place);
    }

    /// <summary>0 → "A", 25 → "Z", 26 → "AA" (so very long songs still get unique letters).</summary>
    private static string LetterFor(int groupIndex)
    {
        string letters = "";
        int remaining = groupIndex;
        while (remaining >= 0)
        {
            letters = (char)('A' + remaining % LettersInAlphabet) + letters;
            remaining = remaining / LettersInAlphabet - 1;
        }

        return letters;
    }
}
