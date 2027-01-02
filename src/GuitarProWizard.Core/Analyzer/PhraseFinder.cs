using GuitarProWizard.Core.Maps;

namespace GuitarProWizard.Core.Analyzer;

/// <summary>A phrase of one track.</summary>
/// <param name="Start">Ticks from the start of the table.</param>
/// <param name="End">Where the next phrase begins, or the end of the bar in which the music stops.</param>
/// <param name="Bar">The bar it begins in, as written (from 0).</param>
/// <param name="Signs">Why it begins there; never empty.</param>
public sealed record Phrase(int Start, int End, int Bar, double Bars, IReadOnlyList<PhraseSign> Signs)
{
    /// <summary>"It begins after a rest, at a bar line."</summary>
    public string Reason => "It begins " + string.Join(", ", Signs.Select(WordsOf)) + ".";

    private static string WordsOf(PhraseSign sign) => sign switch
    {
        PhraseSign.TrackStart => "with the first note of the track",
        PhraseSign.Section => "with a section",
        PhraseSign.LongRest => "after a long rest",
        PhraseSign.Rest => "after a rest",
        PhraseSign.LongNote => "after a long note",
        PhraseSign.Leap => "with a leap",
        PhraseSign.RepeatedRun => "with notes that came before",
        PhraseSign.SlurEnd => "after a slur",
        _ => "at a bar line",
    };
}

/// <summary>
/// Cuts a track into phrases. Every gap between two notes has a strength from its signs, and of all ways to cut the track the one with the best sum is
/// taken: strong gaps, phrases of one to eight bars, and lengths like the one before.
/// </summary>
public static class PhraseFinder
{
    /// <summary>What a border costs: signs that add up to less do not make one.</summary>
    private const double BorderPrice = 0.3;

    private const double ShortestBars = 1;
    private const double LongestBars = 8;
    private const double TooShortPrice = 1;
    private const double TooLongPrice = 0.2;
    private const double UnequalPrice = 0.15;

    /// <summary>No phrase is tried that is longer, as long as there is a border to choose.</summary>
    private const double FarthestBars = 12;

    public static List<Phrase> Find(NoteTable table, int track, SongMap map)
    {
        var gaps = PhraseSigns.Read(table, track, map);
        var barEnds = BarEnds(table);
        var phrases = new List<Phrase>();
        for (int first = 0; first < gaps.Count;)
        {
            int next = first + 1;
            while (next < gaps.Count && !gaps[next].IsFixed)
            {
                next++;
            }

            var part = gaps.GetRange(first, next - first);
            int end = EndOfPart(table, track, part[0].Start, next < gaps.Count ? gaps[next].Start : int.MaxValue, barEnds);
            AddPhrases(table, part, end, phrases);
            first = next;
        }

        return phrases;
    }

    /// <summary>The length most phrases have, in bars and rounded to half bars; the shorter one of two, or null without phrases.</summary>
    public static double? MostCommonBars(IReadOnlyList<Phrase> phrases) => phrases
        .Select(phrase => Math.Max(0.5, Math.Round(phrase.Bars * 2, MidpointRounding.ToZero) / 2))
        .GroupBy(bars => bars)
        .OrderByDescending(group => group.Count())
        .ThenBy(group => group.Key)
        .Select(group => (double?)group.Key)
        .FirstOrDefault();

    private static int[] BarEnds(NoteTable table)
    {
        int end = 0;
        return [.. table.Song.Bars.Select(bar => end += bar.Ticks)];
    }

    /// <summary>The end of the bar in which the last note before the next part sounds: a phrase is not shorter because its last note is.</summary>
    private static int EndOfPart(NoteTable table, int track, int from, int next, int[] barEnds)
    {
        int lastSound = Enumerable.Range(0, table.RowCount)
            .Where(row => table.Value(NoteProperty.Track, row) == track && table.Value(NoteProperty.Start, row) >= from && table.Value(NoteProperty.Start, row) < next)
            .Max(row => table.Value(NoteProperty.Start, row) + table.Value(NoteProperty.Length, row));
        int barEnd = barEnds.FirstOrDefault(end => end >= lastSound, lastSound);
        return Math.Min(next, barEnd);
    }

    private static void AddPhrases(NoteTable table, List<PhraseGap> part, int end, List<Phrase> phrases)
    {
        double measure = TrackStarts.MeasureTicks(table, part[0].Row);
        // A gap with fewer signs never pays; the bar lines stay, so that a long part without any sign can be cut too.
        var borders = part.Where((gap, index) => index == 0 || gap.Strength >= BorderPrice || gap.Signs.Contains(PhraseSign.BarLine)).ToList();
        double[] places = [.. borders.Select(gap => gap.Start / measure), end / measure];
        var chosen = BestBorders([.. borders.Select(gap => gap.Strength)], places);
        for (int index = 0; index < chosen.Count; index++)
        {
            var border = borders[chosen[index]];
            int phraseEnd = index + 1 < chosen.Count ? borders[chosen[index + 1]].Start : end;
            phrases.Add(new Phrase(border.Start, phraseEnd, table.Value(NoteProperty.Bar, border.Row), (phraseEnd - border.Start) / measure, border.Signs));
        }
    }

    /// <summary>
    /// The numbers of the borders phrases begin at. For each pair of borders that could hold a phrase the best way up to there is kept, because the length of
    /// that phrase decides what the next one costs.
    /// </summary>
    private static List<int> BestBorders(double[] strengths, double[] places)
    {
        int end = places.Length - 1;
        var ways = new Dictionary<int, Way>[places.Length];
        ways[0] = [];
        for (int to = 1; to <= end; to++)
        {
            ways[to] = [];
            for (int from = to - 1; from >= 0 && (from == to - 1 || places[to] - places[from] <= FarthestBars); from--)
            {
                double bars = places[to] - places[from];
                double own = (to < end ? strengths[to] - BorderPrice : 0) - LengthPrice(bars);
                var best = from == 0 ? new Way(own, -1) : null;
                foreach (var (before, way) in ways[from])
                {
                    double value = way.Value + own - UnequalCost(places[from] - places[before], bars);
                    if (best is null || value > best.Value)
                    {
                        best = new Way(value, before);
                    }
                }

                ways[to][from] = best!;
            }
        }

        var chosen = new List<int>();
        int place = end;
        int start = ways[end].MaxBy(way => way.Value.Value).Key;
        while (start >= 0)
        {
            chosen.Add(start);
            (place, start) = (start, ways[place][start].Before);
        }

        chosen.Reverse();
        return chosen;
    }

    private static double LengthPrice(double bars)
    {
        double tooShort = Math.Max(0, ShortestBars - bars) * TooShortPrice;
        double tooLong = Math.Max(0, bars - LongestBars) * TooLongPrice;
        return tooShort + tooLong;
    }

    private static double UnequalCost(double before, double bars) => UnequalPrice * Math.Abs(before - bars) / Math.Max(before, bars);

    /// <param name="Before">The border the phrase before begins at; -1 when there is none.</param>
    private sealed record Way(double Value, int Before);
}
