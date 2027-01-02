namespace GuitarProWizard.Core.Analyzer;

/// <summary>One combination of values, in the order of the rules, with the notes that have it and the ticks they sound.</summary>
public sealed record CountRow(IReadOnlyList<int> Values, long Notes, long Ticks);

/// <summary>
/// Everything that was counted. <paramref name="WithoutValue"/> are notes the filters let through that lack a value a rule asks for (the pitch of a drum
/// hit, the scale step where the map has no scale); they are in no row.
/// </summary>
public sealed record CountTotals(long Notes, long Ticks, long WithoutValue, int Bars, double Seconds)
{
    public static CountTotals None { get; } = new(0, 0, 0, 0, 0);

    public static CountTotals operator +(CountTotals left, CountTotals right) =>
        new(left.Notes + right.Notes, left.Ticks + right.Ticks, left.WithoutValue + right.WithoutValue, left.Bars + right.Bars, left.Seconds + right.Seconds);
}

/// <summary>A row as it is shown. The amount is notes or ticks, as the request counts.</summary>
/// <param name="Percentage">Of everything counted. Where a note is counted under each of its techniques, the lines add up to more than 100.</param>
/// <param name="Ratio">Against the largest row: 1 for that one.</param>
public sealed record CountLine(IReadOnlyList<int> Values, long Amount, double Percentage, double Ratio, double PerSecond, double PerBar);

/// <summary>The lines that are shown, and the sum of the ones that are not (null when every row is shown).</summary>
public sealed record CountList(IReadOnlyList<CountLine> Lines, CountLine? Others);

/// <summary>How a count is listed: by the amount (0) or by the value of rule 1, 2 or 3, all rows or only the first ones in that order.</summary>
public sealed record CountOrder(int Column = 0, bool IsRising = false, int? Most = null);

/// <summary>The result of a count. The names of the song say what a track or section number stands for.</summary>
public sealed class CountTable(CountRequest request, NoteTableSong song, IReadOnlyList<CountRow> rows, CountTotals totals)
{
    private const double Hundred = 100;

    public CountRequest Request { get; } = request;

    public NoteTableSong Song { get; } = song;

    public IReadOnlyList<CountRow> Rows { get; } = rows;

    public CountTotals Totals { get; } = totals;

    private long Total => Request.By == CountBy.Notes ? Totals.Notes : Totals.Ticks;

    private long AmountOf(CountRow row) => Request.By == CountBy.Notes ? row.Notes : row.Ticks;

    /// <summary>The top N rows are the first N falling by amount, the bottom N the first N rising. Rows of one amount follow their values, so the order is always the same.</summary>
    public CountList List(CountOrder order)
    {
        var sorted = Rows.ToList();
        sorted.Sort((left, right) => Compare(left, right, order));
        var shown = order.Most is { } most ? sorted.Take(most).ToList() : sorted;
        long largest = Rows.Count == 0 ? 0 : Rows.Max(AmountOf);
        long shownAmount = shown.Sum(AmountOf);
        long allAmount = Rows.Sum(AmountOf);
        var others = shown.Count == Rows.Count ? null : LineOf([], allAmount - shownAmount, largest);
        return new CountList([.. shown.Select(row => LineOf(row.Values, AmountOf(row), largest))], others);
    }

    private int Compare(CountRow left, CountRow right, CountOrder order)
    {
        int first = order.Column == 0 ? AmountOf(left).CompareTo(AmountOf(right)) : left.Values[order.Column - 1].CompareTo(right.Values[order.Column - 1]);
        if (first != 0)
        {
            return order.IsRising ? first : -first;
        }

        for (int index = 0; index < left.Values.Count; index++)
        {
            int byValue = left.Values[index].CompareTo(right.Values[index]);
            if (byValue != 0)
            {
                return byValue;
            }
        }

        return 0;
    }

    private CountLine LineOf(IReadOnlyList<int> values, long amount, long largest) => new(
        values,
        amount,
        Share(amount * Hundred, Total),
        Share(amount, largest),
        Share(amount, Totals.Seconds),
        Share(amount, Totals.Bars));

    private static double Share(double amount, double whole) => whole > 0 ? amount / whole : 0;
}

/// <summary>
/// Adds up the counts of many songs made with one request, song by song, so that a large folder needs only the memory of the combinations that occur. The
/// order of the songs makes no difference to the rows. Tracks and sections are added up by their names, because their numbers differ from song to song.
/// </summary>
public sealed class CountSum(CountRequest request)
{
    private readonly Dictionary<(int, int, int), (long Notes, long Ticks)> found = [];
    private readonly NameList trackNames = new();
    private readonly NameList sectionNames = new();
    private CountTotals totals = CountTotals.None;

    public void Add(CountTable table)
    {
        totals += table.Totals;
        foreach (var row in table.Rows)
        {
            int ValueAt(int index) => index < row.Values.Count ? ValueOfAll(request.Rules[index].Property, row.Values[index], table.Song) : 0;
            var key = (ValueAt(0), ValueAt(1), ValueAt(2));
            var sum = found.GetValueOrDefault(key);
            found[key] = (sum.Notes + row.Notes, sum.Ticks + row.Ticks);
        }
    }

    private int ValueOfAll(NoteProperty property, int value, NoteTableSong song) => property switch
    {
        NoteProperty.Track => trackNames.NumberOf(song.TrackNames[value]),
        NoteProperty.Section => sectionNames.NumberOf(song.SectionNames[value]),
        _ => value,
    };

    public CountTable ToTable()
    {
        int[] ValuesOf((int First, int Second, int Third) key) => [.. new[] { key.First, key.Second, key.Third }.Take(request.Rules.Count)];
        var rows = found.Select(pair => new CountRow(ValuesOf(pair.Key), pair.Value.Notes, pair.Value.Ticks)).ToList();
        return new CountTable(request, new NoteTableSong([], trackNames.All, sectionNames.All), rows, totals);
    }

    private sealed class NameList
    {
        private readonly Dictionary<string, int> numbers = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> names = [];

        public IReadOnlyList<string> All => names;

        public int NumberOf(string name)
        {
            if (!numbers.TryGetValue(name, out int number))
            {
                number = names.Count;
                names.Add(name);
                numbers[name] = number;
            }

            return number;
        }
    }
}
