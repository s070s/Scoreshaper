namespace GuitarProWizard.Core.Analyzer;

/// <summary>The statistics of one property of the notes of a song, a part of it or a folder.</summary>
public sealed class PropertyStats
{
    /// <summary>With fewer values nothing is said about the shape.</summary>
    private const int FewestForShape = 20;

    private const double SkewBorder = 0.5;
    private const double Half = 0.5;

    // Times are added up as fractions of a second, so two equal times can differ in the last digits.
    private const double EqualShare = 1e-9;

    private readonly KeyValuePair<double, double>[] sorted;
    private readonly bool isByTime;
    private readonly double skewness;

    private PropertyStats(ValueCounts counts)
    {
        sorted = [.. counts.Weights];
        isByTime = counts.IsByTime;
        Total = sorted.Sum(entry => entry.Value);
        Average = sorted.Sum(entry => entry.Key * entry.Value) / Total;
        Variance = Moment(2);
        skewness = Variance > 0 ? Moment(3) / Math.Pow(Variance, 1.5) : 0;
        double most = sorted.Max(entry => entry.Value);
        MostCommon = [.. sorted.Where(entry => entry.Value >= most * (1 - EqualShare)).Select(entry => entry.Key)];
        IsClose = counts is { Property: NoteProperty.Tempo, IsByTime: true };
    }

    /// <summary>Null when no note has such a value.</summary>
    public static PropertyStats? Of(ValueCounts counts) => counts.Weights.Count == 0 ? null : new PropertyStats(counts);

    public static PropertyStats? Of(NoteTable table, NoteProperty property, CountScope? scope = null, bool isByTime = false) =>
        Of(ValueCounts.Of(table, property, scope ?? CountScope.WholeSong, isByTime));

    /// <summary>Notes, or ticks (seconds for the tempo) when counted by time.</summary>
    public double Total { get; }

    public double Lowest => sorted[0].Key;

    public double Highest => sorted[^1].Key;

    public double Average { get; }

    /// <summary>Halfway between the lowest and the highest.</summary>
    public double Midpoint => (Lowest + Highest) / 2;

    public double Median => Percentile(50);

    /// <summary>The value that occurs most; several when they occur equally often.</summary>
    public IReadOnlyList<double> MostCommon { get; }

    public double Variance { get; }

    /// <summary>The standard deviation: how far the values usually lie from the average.</summary>
    public double Spread => Math.Sqrt(Variance);

    /// <summary>True when the values were rounded before they were counted.</summary>
    public bool IsClose { get; }

    /// <summary>What stands behind the name of a value: how it was counted.</summary>
    public string Label => (isByTime ? "by time" : "by notes") + (IsClose ? ", close" : "");

    /// <summary>
    /// The value that this many percent of all lie at or below. Between two notes it is taken in a straight line; counted by time it is the value that is
    /// reached at that share of the time.
    /// </summary>
    public double Percentile(double percent)
    {
        double share = Math.Clamp(percent, 0, 100) / 100;
        if (isByTime)
        {
            return ValueAt(share * Total * (1 - EqualShare));
        }

        double place = share * (Total - 1);
        double below = ValueAt(Math.Floor(place) + Half);
        double above = ValueAt(Math.Ceiling(place) + Half);
        return below + ((above - below) * (place - Math.Floor(place)));
    }

    /// <summary>The shape of the values in words; "" when there are too few.</summary>
    public string ShapeWords
    {
        get
        {
            bool isTooFew = !isByTime && Total < FewestForShape;
            if (isTooFew || sorted.Length < 2)
            {
                return "";
            }

            return skewness switch
            {
                < -SkewBorder => "mostly high, some much lower",
                > SkewBorder => "mostly low, some much higher",
                _ => "even",
            };
        }
    }

    private double Moment(int power) => sorted.Sum(entry => Math.Pow(entry.Key - Average, power) * entry.Value) / Total;

    private double ValueAt(double weight)
    {
        double sum = 0;
        foreach (var (value, own) in sorted)
        {
            sum += own;
            if (weight <= sum)
            {
                return value;
            }
        }

        return Highest;
    }
}

/// <summary>The most notes that sound at one moment: how many, and where it is reached first.</summary>
/// <param name="Start">Ticks from the start of the table.</param>
/// <param name="Bar">The bar as written, from 0.</param>
public sealed record NotesAtOnce(int Notes, int Start, int Bar)
{
    // A tuplet's note can end one tick behind the start of the next one.
    private const int RoundingTicks = 1;

    /// <summary>Null when nothing sounds. A note that ends where the next one starts does not sound together with it.</summary>
    public static NotesAtOnce? Most(NoteTable table, CountScope? scope = null)
    {
        var asked = scope ?? CountScope.WholeSong;
        var rows = Enumerable.Range(0, table.RowCount)
            .Where(row => asked.HoldsBar(table.Value(NoteProperty.Bar, row)) && asked.HoldsTrack(table.Value(NoteProperty.Track, row)))
            .OrderBy(row => table.Value(NoteProperty.Start, row));
        var ends = new PriorityQueue<int, int>();
        NotesAtOnce? most = null;
        foreach (int row in rows)
        {
            int start = table.Value(NoteProperty.Start, row);
            while (ends.TryPeek(out int end, out _) && end <= start + RoundingTicks)
            {
                ends.Dequeue();
            }

            int ownEnd = start + table.Value(NoteProperty.Length, row);
            ends.Enqueue(ownEnd, ownEnd);
            if (ends.Count > (most?.Notes ?? 0))
            {
                most = new NotesAtOnce(ends.Count, start, table.Value(NoteProperty.Bar, row));
            }
        }

        return most;
    }
}
