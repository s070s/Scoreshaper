using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Analysis;

/// <summary>OWNER: module B. Finds all Pattern occurrences (IDs by first appearance). Always runs.</summary>
public static class PatternFinder
{
    /// <param name="matcher">The song's matcher, when one exists already (its bar keys are then reused).</param>
    public static List<PatternOccurrence> Find(SongMusic music, MatchSettings settings, PatternMatcher? matcher = null)
    {
        if (music.Tracks.Count == 0 || music.BarCount == 0)
        {
            return [];
        }

        return new PatternSearch(music, settings, matcher ?? new PatternMatcher(music, settings)).Run();
    }
}

/// <summary>
/// Scans bars left to right. At each free bar it tries the longest block first and looks for later copies that do
/// not overlap anything found so far. A "lane" is either all tracks together or, with "match across tracks", one track.
/// </summary>
internal sealed class PatternSearch
{
    private const string PatternIdPrefix = "P";
    private const int ShortestAllowedPattern = 1;

    private readonly SongMusic music;
    private readonly MatchSettings settings;
    private readonly PatternMatcher matcher;
    private readonly int[] lanes;
    private readonly bool[][] usedBars;
    private readonly List<BarPosition> allPositions = [];
    private readonly Dictionary<int, List<BarPosition>> positionsByFirstBarKey = [];
    private readonly List<PatternOccurrence> occurrences = [];
    private int patternCount;

    public PatternSearch(SongMusic music, MatchSettings settings, PatternMatcher matcher)
    {
        this.music = music;
        this.settings = settings;
        this.matcher = matcher;
        lanes = settings.MatchAcrossTracks
            ? Enumerable.Range(0, music.Tracks.Count).ToArray()
            : [PatternMatcher.AllTracks];
        usedBars = lanes.Select(_ => new bool[music.BarCount]).ToArray();
    }

    public List<PatternOccurrence> Run()
    {
        BuildPositionIndex();
        for (int bar = 0; bar < music.BarCount; bar++)
        {
            for (int laneSlot = 0; laneSlot < lanes.Length; laneSlot++)
            {
                TryStartPatternAt(new BarPosition(laneSlot, bar));
            }
        }

        return occurrences;
    }

    /// <summary>Positions sorted by bar, then lane; with exact matching they are also grouped by bar key.</summary>
    private void BuildPositionIndex()
    {
        for (int bar = 0; bar < music.BarCount; bar++)
        {
            for (int laneSlot = 0; laneSlot < lanes.Length; laneSlot++)
            {
                var position = new BarPosition(laneSlot, bar);
                allPositions.Add(position);
                if (matcher.CanUseBarKeys)
                {
                    AddToKeyIndex(position);
                }
            }
        }
    }

    private void AddToKeyIndex(BarPosition position)
    {
        int key = matcher.BarKey(lanes[position.LaneSlot], position.Bar);
        if (!positionsByFirstBarKey.TryGetValue(key, out var positions))
        {
            positions = [];
            positionsByFirstBarKey[key] = positions;
        }

        positions.Add(position);
    }

    private void TryStartPatternAt(BarPosition start)
    {
        int longest = Math.Min(settings.MaximumPatternBars, music.BarCount - start.Bar);
        int shortest = Math.Max(ShortestAllowedPattern, settings.MinimumPatternBars);
        for (int length = longest; length >= shortest; length--)
        {
            if (!IsFreeMusic(start, length))
            {
                continue;
            }

            var copies = FindLaterCopies(start, length);
            if (copies.Count > 0)
            {
                RecordPattern(start, length, copies);
                return;
            }
        }
    }

    private List<(BarPosition Position, int Shift)> FindLaterCopies(BarPosition start, int length)
    {
        var copies = new List<(BarPosition Position, int Shift)>();
        var firstBars = BarRange(start.Bar, length);
        // Copies on the same lane must come after the block; other lanes may play it at the same time.
        var nextFreeBar = new int[lanes.Length];
        Array.Fill(nextFreeBar, start.Bar);
        nextFreeBar[start.LaneSlot] = start.Bar + length;

        foreach (var candidate in CandidatesFor(start))
        {
            if (candidate.Bar < nextFreeBar[candidate.LaneSlot] || candidate.Bar + length > music.BarCount)
            {
                continue;
            }

            if (!IsFreeMusic(candidate, length) || !KeysCanMatch(start, candidate, length))
            {
                continue;
            }

            var match = matcher.Compare(
                lanes[start.LaneSlot], firstBars, lanes[candidate.LaneSlot], BarRange(candidate.Bar, length));
            if (match.IsSame)
            {
                copies.Add((candidate, match.Shift));
                nextFreeBar[candidate.LaneSlot] = candidate.Bar + length;
            }
        }

        return copies;
    }

    private List<BarPosition> CandidatesFor(BarPosition start)
    {
        if (!matcher.CanUseBarKeys)
        {
            return allPositions;
        }

        int key = matcher.BarKey(lanes[start.LaneSlot], start.Bar);
        return positionsByFirstBarKey.GetValueOrDefault(key) ?? [];
    }

    private bool KeysCanMatch(BarPosition first, BarPosition candidate, int length)
    {
        if (!matcher.CanUseBarKeys)
        {
            return true;
        }

        for (int offset = 0; offset < length; offset++)
        {
            int firstKey = matcher.BarKey(lanes[first.LaneSlot], first.Bar + offset);
            int candidateKey = matcher.BarKey(lanes[candidate.LaneSlot], candidate.Bar + offset);
            if (firstKey != candidateKey)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The block is not part of another occurrence and holds at least one note (all-empty is not a Pattern).</summary>
    private bool IsFreeMusic(BarPosition start, int length)
    {
        bool hasNotes = false;
        for (int bar = start.Bar; bar < start.Bar + length; bar++)
        {
            if (usedBars[start.LaneSlot][bar])
            {
                return false;
            }

            hasNotes = hasNotes || !IsBarEmpty(start.LaneSlot, bar);
        }

        return hasNotes;
    }

    private bool IsBarEmpty(int laneSlot, int bar)
    {
        int lane = lanes[laneSlot];
        return lane == PatternMatcher.AllTracks ? music.IsBarEmpty(bar) : music.Tracks[lane].Bars[bar].IsEmpty;
    }

    private void RecordPattern(BarPosition start, int length, List<(BarPosition Position, int Shift)> copies)
    {
        patternCount++;
        string patternId = PatternIdPrefix + patternCount;
        AddOccurrence(patternId, start, length, 0);
        foreach (var (position, shift) in copies)
        {
            AddOccurrence(patternId, position, length, shift);
        }
    }

    private void AddOccurrence(string patternId, BarPosition position, int length, int shift)
    {
        Array.Fill(usedBars[position.LaneSlot], true, position.Bar, length);
        int lane = lanes[position.LaneSlot];
        int trackIndex = lane == PatternMatcher.AllTracks ? PatternMatcher.AllTracks : music.Tracks[lane].TrackIndex;
        occurrences.Add(new PatternOccurrence(patternId, position.Bar, length, trackIndex, shift));
    }

    private static int[] BarRange(int firstBar, int length) => Enumerable.Range(firstBar, length).ToArray();

    private readonly record struct BarPosition(int LaneSlot, int Bar);
}
