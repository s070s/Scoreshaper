namespace GuitarProWizard.Core.Analyzer;

/// <summary>
/// How often (or how long) each value of a property occurs. It holds one entry for each value, not for each note, so the values of a whole folder can be
/// joined and their median stays exact.
/// </summary>
public sealed class ValueCounts(NoteProperty property, bool isByTime)
{
    /// <summary>The tempo of a bar is worked out from its length and its seconds; finer steps than this would only be rounding.</summary>
    private const int TempoStepsPerBeat = 10;

    private const double QuarterTicks = 960;
    private const double SecondsPerMinute = 60;

    private readonly SortedDictionary<double, double> weights = [];

    public NoteProperty Property { get; } = property;

    /// <summary>True when a value counts as long as it lasts, false when every note counts the same.</summary>
    public bool IsByTime { get; } = isByTime;

    /// <summary>The values, rising, each with its number of notes or its time (ticks; seconds for the tempo).</summary>
    public IReadOnlyDictionary<double, double> Weights => weights;

    /// <summary>The properties whose values are amounts: an average says something about them. The name of a note or a track is none.</summary>
    public static IReadOnlyList<NoteProperty> NumberProperties { get; } =
    [
        NoteProperty.Pitch, NoteProperty.Length, NoteProperty.Loudness, NoteProperty.Tempo, NoteProperty.Interval, NoteProperty.Octave, NoteProperty.Fret, NoteProperty.String,
    ];

    public static ValueCounts Of(NoteTable table, NoteProperty property, CountScope scope, bool isByTime)
    {
        var counts = new ValueCounts(property, isByTime);
        if (property == NoteProperty.Tempo && isByTime)
        {
            counts.AddTempoOfBars(table, scope);
            return counts;
        }

        var values = table.Column(property);
        var lengths = table.Column(NoteProperty.Length);
        var bars = table.Column(NoteProperty.Bar);
        var tracks = table.Column(NoteProperty.Track);
        for (int row = 0; row < values.Length; row++)
        {
            if (values[row] != NoteTable.None && scope.HoldsBar(bars[row]) && scope.HoldsTrack(tracks[row]))
            {
                counts.Add(values[row], isByTime ? lengths[row] : 1);
            }
        }

        return counts;
    }

    /// <summary>The tempo lasts through rests too, and two tracks do not make it last longer, so it is read from the bars.</summary>
    private void AddTempoOfBars(NoteTable table, CountScope scope)
    {
        foreach (var bar in table.Song.Bars.Where(bar => bar.Seconds > 0 && scope.HoldsBar(bar.Bar)))
        {
            double tempo = bar.Ticks / QuarterTicks * SecondsPerMinute / bar.Seconds;
            Add(Math.Round(tempo * TempoStepsPerBeat) / TempoStepsPerBeat, bar.Seconds);
        }
    }

    /// <summary>Joins the values of another song, counted in the same way.</summary>
    public void Add(ValueCounts other)
    {
        if (other.Property != Property || other.IsByTime != IsByTime)
        {
            throw new ArgumentException("Only counts of one property, counted in one way, can be joined.", nameof(other));
        }

        foreach (var (value, weight) in other.weights)
        {
            Add(value, weight);
        }
    }

    private void Add(double value, double weight) => weights[value] = weights.GetValueOrDefault(value) + weight;
}
