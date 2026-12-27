using System.Globalization;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A curve on Guitar Pro's bend grid: points (position 0 to 60 across the note, height in quarter tones) that snap to the grid, 12 steps across the note and a quarter tone up.
/// The first point is at position 0 and the last at the note's end (<see cref="GuitarBendKind.EndOffset"/>), so a new curve spans the whole note; a whammy bar move of a song keeps its own
/// first and last place (<see cref="Load"/>). Only the height of these two points moves.
/// A Guitar Pro 7 file keeps at most four points, and with four the two middle ones at one height (alphaTab's writer drops a longer bend and bends the heights of unequal middle points), so a curve has at most
/// four points: a point added to a three-point curve takes the height of its middle point, and the two middle points of a four-point curve move up and down together.
/// The height range is a parameter (bend: 0 to 3 tones, so a whammy bar can use a range below zero). <see cref="GuitarBendCommand"/> writes these points as the note's bend points, without a flat end or start (<see cref="WithoutFlatEnds"/>).
/// </summary>
public sealed class BendGraph
{
    public const int TimeSteps = 12;
    public const int OffsetPerStep = GuitarBendKind.EndOffset / TimeSteps;
    public const int HighestQuarters = 12;
    public const int MostPoints = 4;
    private const int QuartersPerTone = 4;
    private const int MostTonesWithQuarterLines = 4;

    private static readonly IReadOnlyList<(int Offset, int Value)> DefaultCurve = GuitarBendKind.Bend.Points(GuitarBendSettings.Default.Quarters);

    private readonly List<(int Offset, int Value)> points = [];

    public BendGraph(int lowest = 0, int highest = HighestQuarters)
    {
        if (highest <= lowest)
        {
            throw new ArgumentException("The highest height must be above the lowest.", nameof(highest));
        }

        Lowest = lowest;
        Highest = highest;
        Load(DefaultCurve);
    }

    /// <summary>A grid of this range, grown to the next whole tone where the curve goes beyond it, so a large move of a song is shown as it is.</summary>
    public static BendGraph For(int lowest, int highest, IEnumerable<(int Offset, int Value)> curve)
    {
        var heights = curve.Select(point => point.Value).ToList();
        int lowestHeight = heights.Count == 0 ? lowest : heights.Min();
        int highestHeight = heights.Count == 0 ? highest : heights.Max();
        int toneBelow = (int)Math.Floor((double)lowestHeight / QuartersPerTone) * QuartersPerTone;
        int toneAbove = (int)Math.Ceiling((double)highestHeight / QuartersPerTone) * QuartersPerTone;
        return new BendGraph(Math.Min(lowest, toneBelow), Math.Max(highest, toneAbove));
    }

    /// <summary>Whether the grid has room for a line at every quarter tone; a larger grid draws the whole tones only.</summary>
    public bool DrawsQuarterLines => Highest - Lowest <= MostTonesWithQuarterLines * QuartersPerTone;

    /// <summary>The lowest and highest height of the grid, in quarter tones.</summary>
    public int Lowest { get; }

    public int Highest { get; }

    /// <summary>The points in time order, at least two.</summary>
    public IReadOnlyList<(int Offset, int Value)> Points => points;

    /// <summary>The highest height of the curve (the one a bend limit is checked against).</summary>
    public int Peak => points.Max(point => point.Value);

    /// <summary>The nearest grid spot to a position and height (a position outside the note or a height outside the grid goes to the edge).</summary>
    public (int Offset, int Value) Snap(double offset, double value) =>
        (Math.Clamp((int)Math.Round(offset / OffsetPerStep, MidpointRounding.AwayFromZero) * OffsetPerStep, 0, GuitarBendKind.EndOffset), Math.Clamp((int)Math.Round(value, MidpointRounding.AwayFromZero), Lowest, Highest));

    /// <summary>
    /// Replaces the curve with these points in time order. The first and the last keep their own height and move to position 0 and the note's end, or with
    /// <paramref name="keepsEndPlaces"/> stay at the step nearest their place (<see cref="EndPlaces"/>); the points between them snap to the steps inside
    /// these two, and of two on one step the last stays. So a very quick bend still starts where it starts.
    /// A curve a file cannot keep (more than four points, or four with middle points of two heights) is cut to its start, its middle point farthest from the start's height, and its end.
    /// Fewer than two points leave the default bend.
    /// </summary>
    public void Load(IEnumerable<(int Offset, int Value)> newPoints, bool keepsEndPlaces = false)
    {
        var ordered = newPoints.OrderBy(point => point.Offset).ToList();
        if (ordered.Count < 2)
        {
            ordered = [.. DefaultCurve];
        }

        var (firstOffset, lastOffset) = keepsEndPlaces ? EndPlaces(ordered) : (0, GuitarBendKind.EndOffset);
        var start = (Offset: firstOffset, Snap(ordered[0].Offset, ordered[0].Value).Value);
        var end = (Offset: lastOffset, Snap(ordered[^1].Offset, ordered[^1].Value).Value);
        var between = ordered[1..^1].Select(point => SnapInside(point, firstOffset, lastOffset)).GroupBy(point => point.Offset).Select(group => group.Last());
        points.Clear();
        points.AddRange(FitToFile([start, .. between, end]));
    }

    /// <summary>The steps nearest the first and last place, at least one step apart, and two where a point stands between them.</summary>
    private (int First, int Last) EndPlaces(List<(int Offset, int Value)> ordered)
    {
        int room = ordered.Count > 2 ? 2 * OffsetPerStep : OffsetPerStep;
        int first = Math.Min(Snap(ordered[0].Offset, 0).Offset, GuitarBendKind.EndOffset - room);
        int last = Math.Max(Snap(ordered[^1].Offset, 0).Offset, first + room);
        return (first, last);
    }

    /// <summary>The grid spot of a point between the two ends: never on the first or the last point's step.</summary>
    private (int Offset, int Value) SnapInside((int Offset, int Value) point, int firstOffset, int lastOffset)
    {
        var (snappedOffset, snappedValue) = Snap(point.Offset, point.Value);
        return (Math.Clamp(snappedOffset, firstOffset + OffsetPerStep, lastOffset - OffsetPerStep), snappedValue);
    }

    private static List<(int Offset, int Value)> FitToFile(List<(int Offset, int Value)> curve)
    {
        bool fits = curve.Count < MostPoints || (curve.Count == MostPoints && curve[1].Value == curve[2].Value);
        // One move held before and after it fits too: a file keeps its two points at their own places.
        fits = fits || (curve.Count == MostPoints && WithoutFlatEnds(curve, point => point.Value).Count == 2);
        return fits ? curve : [curve[0], curve[1..^1].MaxBy(point => Math.Abs(point.Value - curve[0].Value)), curve[^1]];
    }

    /// <summary>
    /// The curve without a flat end or a flat start, the form of Guitar Pro's own standard bend: the point before a flat end is the end and keeps its own place (0:0 15:4 for a bend that
    /// arrives after a quarter), and the same at the start. A bend holds its first height until the first point and its last height after the last. alphaTab would cut the middle point
    /// of a flat piece and stretch the move over the whole note. At least two points stay.
    /// </summary>
    public static List<T> WithoutFlatEnds<T>(IReadOnlyList<T> curve, Func<T, double> heightOf)
    {
        var kept = curve.ToList();
        if (kept.Count > 2 && kept.All(point => heightOf(point) == heightOf(kept[0])))
        {
            return [kept[0], kept[^1]];
        }

        while (kept.Count > 2 && heightOf(kept[^1]) == heightOf(kept[^2]))
        {
            kept.RemoveAt(kept.Count - 1);
        }

        while (kept.Count > 2 && heightOf(kept[0]) == heightOf(kept[1]))
        {
            kept.RemoveAt(0);
        }

        return kept;
    }

    /// <summary>
    /// The points a note keeps of this curve, the same in the song and in a saved file: without a flat end or start, and without what alphaTab drops when the bar is finished
    /// (only the middle points that rise above both, and none for a curve that starts raised and ends lower). Two curves with the same result are the same bend,
    /// so a bend read from a note is matched with a kind and height by this.
    /// </summary>
    public static List<(int Offset, int Value)> ForFile(IReadOnlyList<(int Offset, int Value)> curve)
    {
        var fitted = WithoutFlatEnds(FitToFile([.. curve]), point => point.Value);
        int ceiling = Math.Max(fitted[0].Value, fitted[^1].Value);
        bool fallsFromRaised = fitted[0].Value > 0 && fitted[^1].Value < fitted[0].Value;
        return [fitted[0], .. fitted[1..^1].Where(point => !fallsFromRaised && point.Value > ceiling), fitted[^1]];
    }

    /// <summary>
    /// Adds a point at the grid spot nearest the position; the index it got, or -1 when that position has a point already, lies outside the first and last point, or the curve has four points.
    /// A point that makes four takes the height of the middle point it joins; any other keeps the height given.
    /// </summary>
    public int Add(double offset, double value)
    {
        var (snappedOffset, snappedValue) = Snap(offset, value);
        bool isOutside = snappedOffset < points[0].Offset || snappedOffset > points[^1].Offset;
        if (points.Count >= MostPoints || isOutside || points.Any(point => point.Offset == snappedOffset))
        {
            return -1;
        }

        int index = points.FindIndex(point => point.Offset > snappedOffset);
        int height = points.Count == MostPoints - 1 ? points[1].Value : snappedValue;
        points.Insert(index, (snappedOffset, height));
        return index;
    }

    /// <summary>
    /// Moves a point to the grid spot nearest the position and height. The first and last point only change height; any other stays one step away from its neighbours,
    /// and with four points the other middle point goes to the same height. True when the point moved.
    /// </summary>
    public bool Move(int index, double offset, double value)
    {
        if (index < 0 || index >= points.Count)
        {
            return false;
        }

        var (snappedOffset, snappedValue) = Snap(offset, value);
        bool isEnd = index == 0 || index == points.Count - 1;
        int newOffset = isEnd ? points[index].Offset : Math.Clamp(snappedOffset, points[index - 1].Offset + OffsetPerStep, points[index + 1].Offset - OffsetPerStep);
        if ((newOffset, snappedValue) == points[index])
        {
            return false;
        }

        points[index] = (newOffset, snappedValue);
        if (points.Count == MostPoints && !isEnd)
        {
            int partner = MostPoints - 1 - index;
            points[partner] = (points[partner].Offset, snappedValue);
        }

        return true;
    }

    /// <summary>Takes a point off; refused (false) for the first and last point, which keeps at least two points and the span of the note.</summary>
    public bool Remove(int index)
    {
        if (index <= 0 || index >= points.Count - 1)
        {
            return false;
        }

        points.RemoveAt(index);
        return true;
    }

    /// <summary>The height of the straight line between the points at this position; before the first and after the last point, their height.</summary>
    public double ValueAt(double offset)
    {
        if (offset <= points[0].Offset)
        {
            return points[0].Value;
        }

        for (int index = 1; index < points.Count; index++)
        {
            var (before, after) = (points[index - 1], points[index]);
            if (offset <= after.Offset)
            {
                return before.Value + ((after.Value - before.Value) * (offset - before.Offset) / (after.Offset - before.Offset));
            }
        }

        return points[^1].Value;
    }

    /// <summary>The curve as text, "0:0 15:4 60:4" (position:height), which a dialog setting keeps.</summary>
    public string ToText() => TextOf(points);

    public static string TextOf(IEnumerable<(int Offset, int Value)> curve) =>
        string.Join(' ', curve.Select(point => string.Create(CultureInfo.InvariantCulture, $"{point.Offset}:{point.Value}")));

    /// <summary>Reads the text of <see cref="ToText"/>; false when it is not that.</summary>
    public static bool TryParse(string text, out List<(int Offset, int Value)> curve)
    {
        curve = [];
        foreach (string pair in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = pair.Split(':');
            if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int offset) || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
            {
                return false;
            }

            curve.Add((offset, value));
        }

        return curve.Count >= 2;
    }

    /// <summary>The note's bend as the window draws it (position 0 to 60, height in quarter tones), over the whole note; none for a note with no bend.</summary>
    public static IReadOnlyList<(int Offset, int Value)> ReadPoints(Note note) =>
        note.BendPoints is { Count: >= 2 } points ? AsDrawn([.. points.Select(point => ((int)Math.Round(point.Offset), (int)Math.Round(point.Value)))]) : [];

    /// <summary>A note's points as the window draws them: the flat start and end that a note leaves out are put back.</summary>
    public static IReadOnlyList<(int Offset, int Value)> AsDrawn(IReadOnlyList<(int Offset, int Value)> notePoints)
    {
        var graph = new BendGraph();
        var curve = notePoints.ToList();

        // A curve that has four points has no room for one more; its first or last point then moves to the edge of the note.
        if (curve[0].Offset > 0 && curve.Count < MostPoints)
        {
            curve.Insert(0, (0, curve[0].Value));
        }

        if (curve[^1].Offset < GuitarBendKind.EndOffset && curve.Count < MostPoints)
        {
            curve.Add((GuitarBendKind.EndOffset, curve[^1].Value));
        }

        graph.Load(curve);
        return graph.Points;
    }

    /// <summary>"" when the points are a curve of the grid that can be written as a bend, else the sentence that says why not.</summary>
    public static string Problem(IReadOnlyList<(int Offset, int Value)> curve, int lowest = 0, int highest = HighestQuarters)
    {
        bool isSpanning = curve.Count >= 2 && curve[0].Offset == 0 && curve[^1].Offset == GuitarBendKind.EndOffset;
        bool isOnGrid = curve.All(point => point.Offset % OffsetPerStep == 0 && point.Value >= lowest && point.Value <= highest);
        bool isInOrder = Enumerable.Range(1, Math.Max(0, curve.Count - 1)).All(index => curve[index].Offset > curve[index - 1].Offset);
        if (!isSpanning || !isOnGrid || !isInOrder)
        {
            return "The bend curve needs a point at the start and at the end of the note, in order, on the grid (up to 3 tones).";
        }

        return curve.All(point => point.Value == 0) ? "The bend curve is flat: lift a point, or use No bend." : "";
    }
}

/// <summary>One curve of the preset list of a graph (the bend's, or the whammy bar's in <see cref="WhammyTool.Presets"/>), made for a height in quarter tones (a size, not a direction).</summary>
public sealed record BendGraphPreset(string Name, Func<int, IReadOnlyList<(int Offset, int Value)>> Points)
{
    /// <summary>A pre-bend and bend starts at half the height, at least a quarter tone.</summary>
    private static IReadOnlyList<(int Offset, int Value)> PreBendAndBendPoints(int height) =>
        [(0, Math.Max(1, height / 2)), (GuitarBendKind.EndOffset / 4, height), (GuitarBendKind.EndOffset, height)];

    /// <summary>The presets of the graph, in the order of its list: the tab editor's curves, with the release and the pre-bend and bend as shapes of their own.</summary>
    public static readonly IReadOnlyList<BendGraphPreset> All =
    [
        new("Bend", GuitarBendKind.Bend.Points),
        new("Bend and release", GuitarBendKind.BendAndRelease.Points),
        new("Release", GuitarBendKind.Release.Points),
        new("Pre-bend", GuitarBendKind.PreBend.Points),
        new("Pre-bend and release", GuitarBendKind.PreBendAndRelease.Points),
        new("Pre-bend and bend", PreBendAndBendPoints),
    ];
}

/// <summary>
/// What a mouse does on the bend graph, in the graph's own units (0 to 1 across the note, 0 to 1 up the grid), so it is tested without a window.
/// A press on a point grabs it, a press on the line adds a point and grabs it, a right press on a point deletes it; a drag moves the grabbed point to the grid.
/// <see cref="Changed"/> comes after every change of the curve.
/// </summary>
public sealed class BendGraphEditor(BendGraph graph)
{
    public BendGraph Graph => graph;

    /// <summary>The point the mouse holds, or -1.</summary>
    public int Grabbed { get; private set; } = -1;

    public event Action? Changed;

    private int chosen;

    /// <summary>The point the keyboard is on (the last one when the curve lost points since).</summary>
    public int Chosen => Math.Min(chosen, graph.Points.Count - 1);

    /// <summary>The chosen point in words, such as "Point 2 of 3, half way, 1 tone".</summary>
    public string ChosenText => $"Point {Chosen + 1} of {graph.Points.Count}, {TimeWords(graph.Points[Chosen].Offset)}, {HeightWords(graph.Points[Chosen].Value)}";

    /// <summary>Goes this many points on (back when negative), no further than the first and last; the sentence to say.</summary>
    public string Choose(int step)
    {
        chosen = Math.Clamp(Chosen + step, 0, graph.Points.Count - 1);
        return ChosenText;
    }

    public string RaiseChosen(int quarters) => MoveChosen(0, quarters);

    public string ShiftChosen(int steps) => MoveChosen(steps * BendGraph.OffsetPerStep, 0);

    /// <summary>A new point on the line, half way to the next one, which is then the chosen point; else why none was added.</summary>
    public string AddAfterChosen()
    {
        if (Chosen == graph.Points.Count - 1)
        {
            return "No point can be added after the end of the note.";
        }

        if (graph.Points.Count >= BendGraph.MostPoints)
        {
            return "A curve keeps at most four points.";
        }

        double middle = (graph.Points[Chosen].Offset + graph.Points[Chosen + 1].Offset) / 2.0;
        int added = graph.Add(middle, graph.ValueAt(middle));
        if (added < 0)
        {
            return "No room for a point here.";
        }

        chosen = added;
        Changed?.Invoke();
        return ChosenText;
    }

    /// <summary>Takes the chosen point off and chooses the one before it.</summary>
    public string DeleteChosen()
    {
        int removed = Chosen;
        if (!graph.Remove(removed))
        {
            return "The first and last points stay.";
        }

        chosen = removed - 1;
        Changed?.Invoke();
        return ChosenText;
    }

    private string MoveChosen(int offsetChange, int heightChange)
    {
        var (offset, value) = graph.Points[Chosen];
        if (graph.Move(Chosen, offset + offsetChange, value + heightChange))
        {
            Changed?.Invoke();
        }

        return ChosenText;
    }

    private static string TimeWords(int offset) => (offset / BendGraph.OffsetPerStep) switch
    {
        0 => "at the start",
        BendGraph.TimeSteps / 4 => "a quarter of the way",
        BendGraph.TimeSteps / 2 => "half way",
        BendGraph.TimeSteps * 3 / 4 => "three quarters of the way",
        BendGraph.TimeSteps => "at the end",
        int step => $"step {step} of {BendGraph.TimeSteps}",
    };

    private static string HeightWords(int quarters)
    {
        if (quarters == 0)
        {
            return "0 tones";
        }

        string size = WhammyTool.ToneWords(Math.Abs(quarters));
        return quarters < 0 ? $"{size} down" : size;
    }

    /// <summary>The place of a point on the graph: 0 to 1 across the note and 0 to 1 from the lowest height to the highest.</summary>
    public (double X, double Y) UnitOf((int Offset, int Value) point) =>
        ((double)point.Offset / GuitarBendKind.EndOffset, (double)(point.Value - graph.Lowest) / (graph.Highest - graph.Lowest));

    /// <summary>The index of the point within the radii of the place, or -1 (the nearest when several).</summary>
    public int PointNear(double x, double y, double radiusX, double radiusY)
    {
        int nearest = -1;
        double nearestDistance = double.MaxValue;
        for (int index = 0; index < graph.Points.Count; index++)
        {
            var (pointX, pointY) = UnitOf(graph.Points[index]);
            double distance = Math.Pow((x - pointX) / radiusX, 2) + Math.Pow((y - pointY) / radiusY, 2);
            if (distance <= 1 && distance < nearestDistance)
            {
                nearest = index;
                nearestDistance = distance;
            }
        }

        return nearest;
    }

    /// <summary>The left button went down: grabs a point under the mouse, else adds one when the mouse is on the line. True when it holds a point now.</summary>
    public bool Press(double x, double y, double radiusX, double radiusY, double lineReach)
    {
        Grabbed = PointNear(x, y, radiusX, radiusY);
        if (Grabbed < 0 && Math.Abs(UnitHeight(graph.ValueAt(x * GuitarBendKind.EndOffset)) - y) <= lineReach)
        {
            Grabbed = graph.Add(x * GuitarBendKind.EndOffset, graph.Lowest + (y * (graph.Highest - graph.Lowest)));
            if (Grabbed >= 0)
            {
                Changed?.Invoke();
            }
        }

        // The keys go on from the point the mouse took.
        chosen = Grabbed >= 0 ? Grabbed : Chosen;

        return Grabbed >= 0;
    }

    /// <summary>The mouse moved with the button down: the grabbed point goes to the grid spot nearest it.</summary>
    public void Drag(double x, double y)
    {
        if (Grabbed >= 0 && graph.Move(Grabbed, x * GuitarBendKind.EndOffset, graph.Lowest + (y * (graph.Highest - graph.Lowest))))
        {
            Changed?.Invoke();
        }
    }

    public void Release() => Grabbed = -1;

    /// <summary>The right button went down: deletes the point under the mouse unless it is the start or end. True when one went.</summary>
    public bool Delete(double x, double y, double radiusX, double radiusY)
    {
        bool isRemoved = graph.Remove(PointNear(x, y, radiusX, radiusY));
        if (isRemoved)
        {
            // A drag that runs would go on with the point that now has the number of the deleted one.
            Grabbed = -1;
            Changed?.Invoke();
        }

        return isRemoved;
    }

    /// <summary>Gives the graph the curve of the preset at the height of the present curve, its farthest point from zero, up or down (the default bend height while it is flat).</summary>
    public void LoadPreset(BendGraphPreset preset) => SetCurve(preset.Points(PresetHeight()));

    private int PresetHeight()
    {
        int farthest = graph.Points.Max(point => Math.Abs(point.Value));
        return farthest > 0 ? farthest : GuitarBendSettings.Default.Quarters;
    }

    /// <summary>The place in the list of the preset that makes exactly this curve at its present height; -1 for a curve that none of them makes.</summary>
    public int PresetIndexOf(IReadOnlyList<BendGraphPreset> presets)
    {
        string shown = graph.ToText();
        int height = PresetHeight();
        for (int index = 0; index < presets.Count; index++)
        {
            var made = new BendGraph(graph.Lowest, graph.Highest);
            made.Load(presets[index].Points(height));
            if (made.ToText() == shown)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>
    /// True for a key (by its WPF name) that would choose a line of the closed preset list. On a curve of one's own such a key opens the list
    /// instead, so the curve is only replaced on purpose.
    /// </summary>
    public static bool KeyWouldChooseAPreset(string keyName)
    {
        bool isLetter = keyName.Length == 1 && char.IsAsciiLetter(keyName[0]);
        return isLetter || keyName is "Up" or "Down" or "Left" or "Right" or "Home" or "End" or "PageUp" or "Prior" or "PageDown" or "Next";
    }

    /// <summary>Gives the graph this curve (snapped, see <see cref="BendGraph.Load"/>); <see cref="Changed"/> comes when it differs from the present one.</summary>
    public void SetCurve(IEnumerable<(int Offset, int Value)> curve, bool keepsEndPlaces = false)
    {
        var before = graph.ToText();
        graph.Load(curve, keepsEndPlaces);
        Grabbed = -1;
        if (graph.ToText() != before)
        {
            Changed?.Invoke();
        }
    }

    private double UnitHeight(double value) => (value - graph.Lowest) / (graph.Highest - graph.Lowest);
}
