namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The drum-staff parts of the mouse state machine (FR-R06, FR-R07, BR-GC14, BR-GC15, BR-GC17): a click with the Pencil puts a hit on a row (another click
/// on the hit takes it off), a drag along a row puts a hit on every grid step, a drag of a hit moves it to another row or step, and hits always snap to the
/// grid. A hit has no length to drag (FR-R05): its mark is the same size everywhere.
/// </summary>
public sealed partial class RollGestures
{
    private List<long> paintTicks = [];

    /// <summary>The length of a new hit: the grid step, written as that note value (BR-GC17); the Editor's note length when the grid is free.</summary>
    private int DrumHitTicks => GridStepTicks > 0 ? GridStepTicks : Math.Max(MinimumTicks, PencilTicks);

    /// <summary>What a Pencil press on empty space starts: a note, a paint along a drum row, or nothing where there is no row.</summary>
    private DragKind EmptySpaceDragWithPencil()
    {
        if (!pressedOnDrums)
        {
            return pressHit.Pitch >= 0 ? DragKind.NewNote : DragKind.Forbidden;
        }

        return pressedRows is not null && pressHit.Pitch >= 0 ? DragKind.Paint : DragKind.Forbidden;
    }

    /// <summary>True when a plain click with the Pencil on a drum hit takes the hit off (FR-R06).</summary>
    private bool IsDrumHitToggle() =>
        pressedRows is not null && pressedTool == RollTool.Pencil && !modifiers.HasFlag(RollModifiers.Shift);

    /// <summary>The rows a drag of hits moved: up from the row of the pressed hit, cut back so no hit leaves the rows.</summary>
    private int RowsMoved(RollDrumRows rows, double y)
    {
        int anchorSlot = rows.SlotOf(anchorPitch) ?? 0;
        int wanted = Math.Clamp(View.ValueAt(y), 0, rows.Count - 1) - anchorSlot;
        var slots = movingNotes.Select(note => rows.SlotOf(note.Pitch) ?? 0).ToList();
        return Math.Clamp(wanted, -slots.Min(), rows.Count - 1 - slots.Max());
    }

    /// <summary>Paint (FR-R07): the grid steps from the press to the pointer that have no hit on the row yet.</summary>
    private void UpdatePaint(double x)
    {
        long first = SnapTick(anchorTick, roundToNearest: true, allowsPastEnd: true);
        long last = SnapTick(View.TickAt(x), roundToNearest: true, allowsPastEnd: true);
        paintTicks = [.. GridTicksBetween(Math.Min(first, last), Math.Max(first, last)).Where(tick => !Model.HasNoteWrittenAt(tick, anchorPitch))];
    }

    /// <summary>
    /// The grid lines from <paramref name="from"/> to <paramref name="to"/>, ends included, step by step in each bar (a last short step never passes the bar line).
    /// After the song end the steps are counted in the bars that would be added there: the hits there add them (FR-A21).
    /// </summary>
    private IEnumerable<long> GridTicksBetween(long from, long to)
    {
        var time = Model.Time;
        if (GridStepTicks <= 0)
        {
            yield return from;
            yield break;
        }

        long tick = from;
        while (tick <= to)
        {
            long next = RollGrid.StepFrom(time, tick, ExactStepTicks, 1);
            if (next > tick)
            {
                yield return tick;
                tick = next;
                continue;
            }

            // A bar without a length (an emptied pickup) takes no hit and has no next grid line: go on in the next bar.
            if (StartOfBarAfter(time, tick) is not { } later)
            {
                yield break;
            }

            tick = later;
        }
    }

    private static long? StartOfBarAfter(RollTimeMap time, long tick)
    {
        for (int bar = 0; bar < time.BarCount; bar++)
        {
            if (time.BarStart(bar) > tick)
            {
                return time.BarStart(bar);
            }
        }

        return null;
    }

    private RollEdit? PaintResult()
    {
        if (paintTicks.Count == 0)
        {
            return null;
        }

        pitchesToHear = [anchorPitch];
        var hits = paintTicks.Select(HitAt).ToList();
        return Edit([], hits, hits.Count == 1 ? "Add hit" : "Add hits", addsBarsAtEnd: true);
    }

    /// <summary>One click: a hit of the grid step's length on the row under the pointer, after the last bar too (the hit then adds bars, FR-A21); null below the rows or where the row has a hit already.</summary>
    private RollEdit? DrumHitResult(long start)
    {
        bool hasRow = pressedRows is not null && anchorPitch >= 0;
        if (!hasRow || Model.HasNoteWrittenAt(start, anchorPitch))
        {
            return null;
        }

        pitchesToHear = [anchorPitch];
        return Edit([], [HitAt(start)], "Add hit", addsBarsAtEnd: true);
    }

    /// <summary>A hit that lasts to the next grid line, so hits on a 7:4 grid fill their group exactly.</summary>
    private RollNoteChange HitAt(long tick)
    {
        bool isOnGrid = GridStepTicks > 0 && Model.Time.BarCount > 0;
        int length = isOnGrid ? (int)(RollGrid.StepFrom(Model.Time, tick, ExactStepTicks, 1) - tick) : DrumHitTicks;
        return new RollNoteChange(tick, length, length, anchorPitch);
    }
}
