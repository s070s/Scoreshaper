using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>What the Point tool does to one point of a curve.</summary>
public enum CurveEdit
{
    Add,
    Move,
    Delete,
}

/// <summary>The curve after an edit, or the sentence that says why the edit cannot be made.</summary>
public sealed record CurveEditResult(IReadOnlyList<PitchWheelPoint>? Points, string Problem)
{
    public static CurveEditResult Done(IReadOnlyList<PitchWheelPoint> points) => new(points, "");

    public static CurveEditResult Refused(string problem) => new(null, problem);
}

/// <summary>
/// The rules of editing the points of a pitch curve (FR-F02, F03, F10, F12), shared by the command and by the drag that shows the curve while it is made.
/// A curve keeps its first and its last point; the points are in time order, one to a tick; no point goes beyond the bend limit.
/// </summary>
public static class RollCurveEdits
{
    private const string BetweenEnds = "A point goes between the first and the last point of the curve.";

    /// <summary>
    /// Adds a point at <paramref name="tick"/>. A note without a curve gets one that starts at its own pitch, bends to the new point and holds it to the note's end
    /// (<paramref name="curveTicks"/>); the first and the last point of a curve that exists are never added.
    /// </summary>
    public static CurveEditResult Add(IReadOnlyList<PitchWheelPoint> points, int curveTicks, int tick, int value, RollCurveLimit limit)
    {
        // A point on the curve changes no sound, so it is allowed where the curve is beyond the limit already (a whammy dive, a big bend).
        bool isOnTheCurve = value == RollCurves.ValueAt(points, tick);
        if (!isOnTheCurve && !limit.Allows(value))
        {
            return CurveEditResult.Refused(limit.Sentence);
        }

        if (points.Count == 0)
        {
            return tick > 0 && tick < curveTicks
                ? CurveEditResult.Done([new PitchWheelPoint(0, 0), new PitchWheelPoint(tick, value), new PitchWheelPoint(curveTicks, value)])
                : CurveEditResult.Refused(BetweenEnds);
        }

        if (tick <= points[0].Tick || tick >= points[^1].Tick)
        {
            return CurveEditResult.Refused(BetweenEnds);
        }

        if (points.Any(point => point.Tick == tick))
        {
            return CurveEditResult.Refused("There is a point at that time already.");
        }

        var added = new List<PitchWheelPoint>(points) { new(tick, value) };
        return CurveEditResult.Done([.. added.OrderBy(point => point.Tick)]);
    }

    /// <summary>Moves the point to a new value and, for a point between the ends, a new tick between its neighbours; the first and the last point keep their tick.</summary>
    public static CurveEditResult Move(IReadOnlyList<PitchWheelPoint> points, int index, int tick, int value, RollCurveLimit limit)
    {
        if (index < 0 || index >= points.Count)
        {
            return CurveEditResult.Refused("There is no such point.");
        }

        if (!limit.Allows(value))
        {
            return CurveEditResult.Refused(limit.Sentence);
        }

        bool isEnd = index == 0 || index == points.Count - 1;
        int newTick = isEnd ? points[index].Tick : tick;
        if (!isEnd && (newTick <= points[index - 1].Tick || newTick >= points[index + 1].Tick))
        {
            return CurveEditResult.Refused("A point stays between the points on each side of it.");
        }

        var moved = points.ToList();
        moved[index] = new PitchWheelPoint(newTick, value);
        return CurveEditResult.Done(moved);
    }

    /// <summary>Deletes the point; the first and the last stay.</summary>
    public static CurveEditResult Delete(IReadOnlyList<PitchWheelPoint> points, int index)
    {
        if (index <= 0 || index >= points.Count - 1)
        {
            return CurveEditResult.Refused("The first and the last point of a curve stay.");
        }

        var kept = points.ToList();
        kept.RemoveAt(index);
        return CurveEditResult.Done(kept);
    }
}

/// <summary>
/// One edit of one curve point by the Point tool (FR-B07): add a point, move one, or delete one. The curve is read from the note (its exact wheel, else its Guitar Pro
/// bend or whammy bar), changed by <see cref="RollCurveEdits"/> and written as the note's exact MIDI wheel (<see cref="NotePerformances"/>): a MIDI save keeps it,
/// a Guitar Pro save rounds it to a bend or a vibrato and warns once (<see cref="NotePerformanceRounding"/>). Pitch, string and rhythm are never touched, so no beat
/// can be skipped. A drum hit has no curve, and a vibrato mark is a wave with no points. Undo puts the note's earlier values back exactly.
/// </summary>
public sealed class RollCurvePointCommand(SelectedItem item, CurveEdit edit, int index, int tick, int value, RollCurveLimit limit) : IEditCommand
{
    private readonly CurveChanges changes = new();

    /// <summary>The note whose curve point is edited, so the Editor can play it with the new curve.</summary>
    public SelectedItem Item => item;

    public string Description => edit switch
    {
        CurveEdit.Add => "Add curve point",
        CurveEdit.Move => "Move curve point",
        _ => "Delete curve point",
    };

    public EditResult Apply(Score score)
    {
        string problem = VelocityNotes.Collect(score, [item], out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        if (notes.Count != 1)
        {
            return EditResult.Refused("Pick one note to edit its curve.");
        }

        var note = notes[0];
        if (note.Beat.Voice.Bar.Staff.IsPercussion)
        {
            return EditResult.Refused("A drum hit has no pitch curve.");
        }

        var curve = RollCurves.OfTie(note);
        if (curve is { HasPoints: false })
        {
            return EditResult.Refused("This note has a vibrato wave, not points. The vibrato tools change it.");
        }

        var now = NotePerformances.Get(note) ?? new NotePerformance();
        var before = curve?.Points ?? [];
        var edited = Edit(before, RollCurves.CurveTicks(note, now));
        if (edited.Points is null)
        {
            return EditResult.Refused(edited.Problem);
        }

        changes.Clear();
        if (before.SequenceEqual(edited.Points) || !changes.Write(note, now with { PitchWheel = edited.Points }))
        {
            return EditResult.Refused("The curve is as it was.");
        }

        return changes.Done();
    }

    public void Undo(Score score) => changes.Undo();

    private CurveEditResult Edit(IReadOnlyList<PitchWheelPoint> points, int curveTicks) => edit switch
    {
        CurveEdit.Add => RollCurveEdits.Add(points, curveTicks, tick, value, limit),
        CurveEdit.Move => RollCurveEdits.Move(points, index, tick, value, limit),
        _ => RollCurveEdits.Delete(points, index),
    };
}
