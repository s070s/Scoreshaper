using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>One written part of a note that is joined: where it starts after the joined note does, how long it is (ticks) and the curve written on it.</summary>
internal readonly record struct CurvePart(int Start, int Length, IList<BendPoint>? Points);

/// <summary>
/// The bend or whammy bar of tied parts that become one note: one curve over the time of them all. Each part keeps its heights and its share of the
/// time, and a part without a curve holds the height the part before it ended at.
/// </summary>
internal sealed class JoinedCurve
{
    private readonly List<(double Tick, double Value)> knots = [];

    private JoinedCurve(List<CurvePart> parts, int total)
    {
        double last = 0;
        foreach (var part in parts)
        {
            if (part.Points is { Count: > 0 } points)
            {
                knots.Add((part.Start, points[0].Value));
                knots.AddRange(points.Select(point => (part.Start + (point.Offset * part.Length / WhammyKind.EndOffset), point.Value)));
                last = points[^1].Value;
                knots.Add((part.Start + part.Length, last));
            }
            else
            {
                knots.Add((part.Start, last));
                knots.Add((part.Start + part.Length, last));
            }
        }

        knots.Add((total, last));
    }

    /// <summary>The curve of the parts over <paramref name="total"/> ticks; null when there is one part only or no part has a curve.</summary>
    public static JoinedCurve? Of(List<CurvePart> parts, int total) =>
        parts.Count > 1 && parts.Any(part => part.Points is { Count: > 0 }) ? new JoinedCurve(parts, total) : null;

    /// <summary>Puts the stretch of the curve on a note as its bend. False when a Guitar Pro file cannot hold it, so it was made simpler.</summary>
    public bool WriteBend(Note note, int from, int to)
    {
        var curve = Slice(from, to);
        BendSlideExclusion.ClearGuitarProBend(note);
        if (curve.All(point => point.Value == 0))
        {
            return true;
        }

        var written = BendGraph.WithoutFlatEnds(curve, point => point.Value);
        bool isHeld = WhammyKind.Problem(written).Length == 0;
        if (!isHeld)
        {
            var graph = BendGraph.For(0, BendGraph.HighestQuarters, curve);
            graph.Load(curve);
            written = BendGraph.WithoutFlatEnds(graph.Points, point => point.Value);
        }

        note.BendType = BendType.Custom;
        written.ForEach(point => note.AddBendPoint(new BendPoint(point.Offset, point.Value)));
        return isHeld;
    }

    /// <summary>The same for the whammy bar of a beat.</summary>
    public bool WriteWhammy(Beat beat, int from, int to)
    {
        var curve = Slice(from, to);
        WhammyCommand.Clear(beat);
        if (curve.All(point => point.Value == 0))
        {
            return true;
        }

        IReadOnlyList<(int Offset, int Value)> written = curve;
        bool isHeld = WhammyKind.Problem(curve).Length == 0;
        if (!isHeld)
        {
            var graph = BendGraph.For(WhammySettings.LowestQuarters, WhammySettings.HighestQuarters, curve);
            graph.Load(curve);
            written = graph.Points;
        }

        beat.WhammyBarType = WhammyType.Custom;
        foreach (var (offset, value) in written)
        {
            beat.AddWhammyBarPoint(new BendPoint(offset, value));
        }

        return isHeld;
    }

    /// <summary>The curve between two ticks on the grid of the graph, without the points that lie on the line between their neighbours.</summary>
    private List<(int Offset, int Value)> Slice(int from, int to)
    {
        var inside = knots.Where(knot => knot.Tick > from && knot.Tick < to);
        var stretch = inside.Prepend((Tick: (double)from, Value: ValueAt(from, isStart: true))).Append((Tick: (double)to, Value: ValueAt(to, isStart: false)));
        var onGrid = stretch
            .Select(knot => (Offset: OnGrid((knot.Tick - from) / (to - from)), Value: (int)Math.Round(knot.Value)))
            .GroupBy(point => point.Offset)
            .Select(group => group.Last())
            .ToList();
        for (int index = 1; index < onGrid.Count - 1;)
        {
            if (IsOnLine(onGrid[index - 1], onGrid[index], onGrid[index + 1]))
            {
                onGrid.RemoveAt(index);
            }
            else
            {
                index++;
            }
        }

        return onGrid;
    }

    private static int OnGrid(double share) => (int)Math.Round(share * BendGraph.TimeSteps) * BendGraph.OffsetPerStep;

    private static bool IsOnLine((int Offset, int Value) before, (int Offset, int Value) point, (int Offset, int Value) after) =>
        (point.Value - before.Value) * (after.Offset - before.Offset) == (after.Value - before.Value) * (point.Offset - before.Offset);

    /// <summary>The height at a tick; where the curve jumps, a stretch that starts there takes the later height and one that ends there the earlier.</summary>
    private double ValueAt(double tick, bool isStart)
    {
        int next = knots.FindIndex(knot => isStart ? knot.Tick > tick : knot.Tick >= tick);
        if (next <= 0)
        {
            return next == 0 ? knots[0].Value : knots[^1].Value;
        }

        var (before, after) = (knots[next - 1], knots[next]);
        return before.Value + ((after.Value - before.Value) * (tick - before.Tick) / (after.Tick - before.Tick));
    }
}

/// <summary>What one join could not keep, for the status line.</summary>
internal sealed class JoinReport
{
    public int LostBends { get; set; }

    public int LostWhammies { get; set; }

    public bool HasSimplerBend { get; set; }

    public bool HasSimplerWhammy { get; set; }

    public IEnumerable<string> Sentences()
    {
        if (LostBends > 0)
        {
            yield return LostBends == 1 ? "The bend of 1 joined note was removed." : $"The bends of {LostBends} joined notes were removed.";
        }

        if (LostWhammies > 0)
        {
            yield return LostWhammies == 1 ? "The whammy bar of 1 joined note was removed." : $"The whammy bars of {LostWhammies} joined notes were removed.";
        }

        if (HasSimplerBend)
        {
            yield return "The joined bend has more turns than a Guitar Pro file keeps, so it was made simpler.";
        }

        if (HasSimplerWhammy)
        {
            yield return "The joined whammy bar move has more turns than a Guitar Pro file keeps, so it was made simpler.";
        }
    }
}

/// <summary>
/// The bends, whammy bar and vibrato of one run of beats that Join makes one note of. Taken before the ties are released, written after the joined
/// note is there.
/// </summary>
internal sealed class JoinedMarks
{
    private readonly List<(int Key, JoinedCurve? Bend, VibratoType Vibrato)> notes = [];
    private JoinedCurve? whammy;
    private VibratoType beatVibrato;
    private int lostBends;
    private int lostWhammies;

    public static JoinedMarks Take(List<Beat> run)
    {
        var lengths = run.Select(beat => RhythmCommand.Ticks(beat.Duration, (int)beat.Dots)).ToList();
        var starts = lengths.Select((_, index) => lengths.Take(index).Sum()).ToList();
        int total = lengths.Sum();
        var marks = new JoinedMarks { beatVibrato = run.Max(beat => beat.Vibrato) };
        var carried = new HashSet<Note>();
        foreach (var note in run[0].Notes)
        {
            var chain = ChainIn(run, note);
            carried.UnionWith(chain);
            var parts = chain.Select((part, index) => new CurvePart(starts[index], lengths[index], part.BendPoints)).ToList();
            int key = Selection.NoteKey(note);
            var vibrato = run.SelectMany(beat => beat.Notes).Where(other => Selection.NoteKey(other) == key).Max(other => other.Vibrato);
            marks.notes.Add((key, JoinedCurve.Of(parts, total), vibrato));
        }

        marks.lostBends = run.Skip(1).SelectMany(beat => beat.Notes)
            .Where(note => !carried.Contains(note) && BendSlideExclusion.HasBend(note))
            .Select(SkipRules.FirstOfTie).Distinct().Count();

        int held = 1;
        while (held < run.Count && IsHeldFrom(run[held - 1], run[held]))
        {
            held++;
        }

        var whammyParts = run.Take(held).Select((beat, index) => new CurvePart(starts[index], lengths[index], beat.WhammyBarPoints)).ToList();
        marks.whammy = JoinedCurve.Of(whammyParts, total);
        // The whammy bar of the first beat stays as it is; that of a later beat goes unless it is part of the held sound.
        marks.lostWhammies = run.Skip(held).Count(beat => beat.WhammyBarPoints is { Count: > 0 });
        return marks;
    }

    /// <summary>Puts the marks on the tied pieces of the joined note, in the order they play.</summary>
    public void Write(List<Beat> pieces, JoinReport report)
    {
        int start = 0;
        foreach (var piece in pieces)
        {
            int end = start + RhythmCommand.Ticks(piece.Duration, (int)piece.Dots);
            piece.Vibrato = beatVibrato;
            if (whammy is not null)
            {
                report.HasSimplerWhammy |= !whammy.WriteWhammy(piece, start, end);
            }

            foreach (var (key, bend, vibrato) in notes)
            {
                var note = piece.Notes.First(other => Selection.NoteKey(other) == key);
                note.Vibrato = vibrato;
                if (bend is not null)
                {
                    report.HasSimplerBend |= !bend.WriteBend(note, start, end);
                }
            }

            start = end;
        }

        report.LostBends += lostBends;
        report.LostWhammies += lostWhammies;
    }

    /// <summary>The note and the notes of the beats after it that are held on from it.</summary>
    private static List<Note> ChainIn(List<Beat> run, Note first)
    {
        var chain = new List<Note> { first };
        foreach (var beat in run.Skip(1))
        {
            var next = beat.Notes.FirstOrDefault(note => note.IsTieDestination && note.TieOrigin == chain[^1]);
            if (next is null)
            {
                break;
            }

            chain.Add(next);
        }

        return chain;
    }

    private static bool IsHeldFrom(Beat before, Beat beat) =>
        beat.Notes.Any(note => note.IsTieDestination && note.TieOrigin is { } origin && before.Notes.Contains(origin));
}
