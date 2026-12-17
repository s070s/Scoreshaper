using System.Globalization;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A curve on Guitar Pro's bend grid: points (position 0 to 60 across the note, height in quarter tones) that snap to the grid, 12 steps across the note and a quarter tone up.
/// The first point is always at position 0 and the last at the note's end (<see cref="GuitarBendKind.EndOffset"/>), so a curve always spans the whole note; only their height moves.
/// A Guitar Pro 7 file keeps at most four points, and with four the two middle ones at one height (alphaTab's writer drops a longer bend and bends the heights of unequal middle points), so a curve has at most
/// four points: a point added to a three-point curve takes the height of its middle point, and the two middle points of a four-point curve move up and down together.
/// The height range is a parameter (bend: 0 to 3 tones, so a whammy bar can use a range below zero). The points are the ones <see cref="GuitarBendCommand"/> writes as the note's bend points.
/// </summary>
public sealed class BendGraph
{
    public const int TimeSteps = 12;
    public const int OffsetPerStep = GuitarBendKind.EndOffset / TimeSteps;
    public const int HighestQuarters = 12;
    public const int MostPoints = 4;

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
    /// Replaces the curve with these points, snapped: points on one spot keep the last, the first moves to position 0 and the last to the note's end.
    /// A curve a file cannot keep (more than four points, or four with middle points of two heights) is cut to its start, its middle point farthest from the start's height, and its end.
    /// Fewer than two points leave the default bend.
    /// </summary>
    public void Load(IEnumerable<(int Offset, int Value)> newPoints)
    {
        var snapped = newPoints.Select(point => Snap(point.Offset, point.Value)).GroupBy(point => point.Offset).Select(group => group.Last()).OrderBy(point => point.Offset).ToList();
        if (snapped.Count < 2)
        {
            snapped = [.. DefaultCurve.Select(point => Snap(point.Offset, point.Value))];
        }

        snapped[0] = (0, snapped[0].Value);
        snapped[^1] = (GuitarBendKind.EndOffset, snapped[^1].Value);
        points.Clear();
        points.AddRange(FitToFile(snapped));
    }

    private static List<(int Offset, int Value)> FitToFile(List<(int Offset, int Value)> curve)
    {
        bool fits = curve.Count < MostPoints || (curve.Count == MostPoints && curve[1].Value == curve[2].Value);
        return fits ? curve : [curve[0], curve[1..^1].MaxBy(point => Math.Abs(point.Value - curve[0].Value)), curve[^1]];
    }

    /// <summary>
    /// The points a note keeps of this curve, the same in the song and in a saved file (alphaTab drops what a Guitar Pro file cannot hold, when the bar is finished): a curve that starts raised keeps its start and end,
    /// any other keeps only the middle points that rise above both its start and end. Two curves with the same result are the same bend, so a bend read from a note is matched with a kind and height by this.
    /// </summary>
    public static List<(int Offset, int Value)> ForFile(IReadOnlyList<(int Offset, int Value)> curve)
    {
        var fitted = FitToFile([.. curve]);
        int ceiling = Math.Max(fitted[0].Value, fitted[^1].Value);
        bool startsRaised = fitted[0].Value > 0;
        return [fitted[0], .. fitted[1..^1].Where(point => !startsRaised && point.Value > ceiling), fitted[^1]];
    }

    /// <summary>
    /// Adds a point at the grid spot nearest the position; the index it got, or -1 when that position has a point already (or is the note's start or end) or the curve has four points.
    /// A point that makes four takes the height of the middle point it joins; any other keeps the height given.
    /// </summary>
    public int Add(double offset, double value)
    {
        var (snappedOffset, snappedValue) = Snap(offset, value);
        if (points.Count >= MostPoints || points.Any(point => point.Offset == snappedOffset))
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

    /// <summary>The height of the straight line between the points at this position.</summary>
    public double ValueAt(double offset)
    {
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

    /// <summary>The note's bend points as grid points (position 0 to 60, height in quarter tones), as <see cref="GuitarBendCommand"/> wrote them; none for a note with no bend.</summary>
    public static IReadOnlyList<(int Offset, int Value)> ReadPoints(Note note)
    {
        var graph = new BendGraph();
        graph.Load((note.BendPoints ?? []).Select(point => ((int)Math.Round(point.Offset), (int)Math.Round(point.Value))));
        return note.BendPoints is { Count: >= 2 } ? graph.Points : [];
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
            Changed?.Invoke();
        }

        return isRemoved;
    }

    /// <summary>Gives the graph the curve of the preset at the height of the present curve, its farthest point from zero, up or down (the default bend height while it is flat).</summary>
    public void LoadPreset(BendGraphPreset preset)
    {
        int farthest = graph.Points.Max(point => Math.Abs(point.Value));
        int height = farthest > 0 ? farthest : GuitarBendSettings.Default.Quarters;
        SetCurve(preset.Points(height));
    }

    /// <summary>Gives the graph this curve (snapped); <see cref="Changed"/> comes when it differs from the present one.</summary>
    public void SetCurve(IEnumerable<(int Offset, int Value)> curve)
    {
        var before = graph.ToText();
        graph.Load(curve);
        Grabbed = -1;
        if (graph.ToText() != before)
        {
            Changed?.Invoke();
        }
    }

    private double UnitHeight(double value) => (value - graph.Lowest) / (graph.Highest - graph.Lowest);
}
