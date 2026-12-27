namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The Cut tool (FR-B08, FR-B10, FR-B35) and the Brush tool (FR-B11, FR-B34) of the mouse state machine. Cut: a click splits the note under the pointer at the
/// snapped mouse time, a drag slices every note the pointer's path crosses; Ctrl when the button is released deletes the part after the cut, Shift the part before.
/// Brush: a drag paints a note of the grid step's length on every grid cell the path crosses; it is greyed out on a drum staff (FR-B11). Each gesture is one undo step.
/// </summary>
public sealed partial class RollGestures
{
    private enum CutKeeps
    {
        Both,
        Before,
        After,
    }

    /// <summary>The notes the pointer has touched so far, each with the tick under the pointer when it first touched it, in the order they were touched.</summary>
    private readonly List<(RollNote Note, long Tick)> cutPlaces = [];

    /// <summary>The cells the brush will paint: where, how long and which pitch (a drum sound on a drum staff), in the order they were painted.</summary>
    private readonly List<(long Tick, int Ticks, int Pitch)> brushCells = [];

    /// <summary>Every cell the stroke has passed (painted or skipped), so a stroke that turns back over its own cells neither paints them twice nor loses them.</summary>
    private readonly HashSet<(long Tick, int Pitch)> brushSeen = [];

    private int brushLastPitch;

    // ----- Cut -----

    /// <summary>Which half a release keeps: Ctrl deletes the part after the cut, Shift the part before; both keys or none keep both halves (FR-B10).</summary>
    private CutKeeps CutKeepsNow()
    {
        bool hasCtrl = modifiers.HasFlag(RollModifiers.Ctrl);
        bool hasShift = modifiers.HasFlag(RollModifiers.Shift);
        if (hasCtrl == hasShift)
        {
            return CutKeeps.Both;
        }

        return hasCtrl ? CutKeeps.Before : CutKeeps.After;
    }

    private void StartCut()
    {
        clickKind = ClickKind.Cut;
        dragKind = pressedOnDrums ? DragKind.Forbidden : DragKind.Cut;
        cutPlaces.Clear();
        pathFrom = boxAnchor;
        if (dragKind == DragKind.Cut)
        {
            MarkCuts(pressX, pressY);
        }
    }

    /// <summary>Adds the notes under the straight path from the last point to this one (sampled like the Erase tool does).</summary>
    private void MarkCuts(double x, double y)
    {
        var (fromX, fromY) = PointOf(pathFrom);
        (x, y) = HeldInGrid(x, y);
        double distance = Math.Sqrt(Math.Pow(x - fromX, 2) + Math.Pow(y - fromY, 2));
        int samples = (int)Math.Ceiling(distance / EraseSamplePixels);
        for (int sample = 0; sample <= samples; sample++)
        {
            double part = samples == 0 ? 1 : sample / (double)samples;
            var hit = RollHitTest.At(Model, View, fromX + ((x - fromX) * part), fromY + ((y - fromY) * part));
            if (hit.Note is { IsFaint: false } note && cutPlaces.All(place => place.Note != note))
            {
                cutPlaces.Add((note, hit.Tick));
            }
        }

        pathFrom = TickAndPitchAt(x, y);
    }

    public const string CutTupletSentence = "Notes of a tuplet cannot be cut here: make them plain first (the tuplet button in the score).";
    public const string CutShortNoteSentence = "This note is not longer than the grid step: choose a smaller grid or hold Alt.";
    public const string CutOnTheEdgeSentence = "The cut would fall on the edge of this note: click nearer to a grid line inside it, or hold Alt.";
    public const string CutOnTheEdgeFreeSentence = "The cut would fall on the edge of this note: click farther inside it.";
    public const string CutGraceSentence = "A grace note takes no time, so it cannot be cut.";

    /// <summary>The cuts that can be made: the touched notes with the snapped tick of the cut. A note that cannot be cut there (<see cref="WhyNoCut"/>) is left out (D-skip).</summary>
    private List<(RollNote Note, long Tick)> CutsNow() => cutPlaces
        .Select(place => (place.Note, Tick: SnapTick(place.Tick, roundToNearest: true)))
        .Where(cut => WhyNoCut(cut.Note, cut.Tick).Length == 0)
        .ToList();

    /// <summary>Why this note cannot be cut at this snapped tick; "" when it can.</summary>
    private string WhyNoCut(RollNote note, long tick)
    {
        if (note.InTuplet)
        {
            return CutTupletSentence;
        }

        if (note.IsGrace)
        {
            return CutGraceSentence;
        }

        if (RollOperations.CutCounts(note, tick))
        {
            return "";
        }

        // With Alt held or Snap off the grid plays no part, so neither a smaller grid nor Alt is advice.
        if (!SnapsNow)
        {
            return CutOnTheEdgeFreeSentence;
        }

        // Only the note's start and end: no grid line lies inside it, wherever it is clicked.
        bool hasNoLineInside = GridStepTicks > 0 && RollOperations.CutPoints(Model.Time, note, ExactStepTicks).Count == 2;
        return hasNoLineInside ? CutShortNoteSentence : CutOnTheEdgeSentence;
    }

    /// <summary>The sentence for the status line while the Cut tool points at a note it cannot cut there; "" otherwise.</summary>
    public string CutHintAt(double x, double y)
    {
        var hit = RollHitTest.At(Model, View, x, y);
        return !IsDrumStaff && hit.Note is { IsFaint: false } note ? WhyNoCut(note, SnapTick(hit.Tick, roundToNearest: true)) : "";
    }

    /// <summary>"Skipped 2 notes of a tuplet." for each reason a touched note was left out, when others were cut.</summary>
    private string LeftOutOfCut()
    {
        var reasons = cutPlaces
            .Select(place => WhyNoCut(place.Note, SnapTick(place.Tick, roundToNearest: true)))
            .Where(reason => reason.Length > 0)
            .GroupBy(reason => reason);
        return string.Join(" ", reasons.Select(group => $"Skipped {RollOperationSupport.Plural(group.Count(), "note")} {WhatOfSkippedCut(group.Key)}."));
    }

    private static string WhatOfSkippedCut(string reason) => reason switch
    {
        CutTupletSentence => SkipRules.WhatOf(SkipReason.Tuplet),
        CutGraceSentence => SkipRules.WhatOf(SkipReason.Grace),
        _ => "where the cut would fall on an edge",
    };

    private RollAction? CutResult()
    {
        var cuts = CutsNow();
        if (cuts.Count == 0)
        {
            var (note, tick) = cutPlaces.FirstOrDefault();
            return note is null ? null : new RollMessage(WhyNoCut(note, SnapTick(tick, roundToNearest: true)));
        }

        var keeps = CutKeepsNow();
        // With free placing the cut can be anywhere: the written notes meet on the nearest 64th.
        var additions = cuts.SelectMany(cut => PiecesKept(cut.Note, cut.Tick, SnapsNow ? cut.Tick : RollOperations.On64th(cut.Tick), keeps)).ToList();
        return Edit(cuts.Select(cut => cut.Note.Item).ToList(), additions, cuts.Count == 1 ? "Cut note" : "Cut notes", leftOut: LeftOutOfCut());
    }

    /// <summary>
    /// Both halves come from the splitting of Split at the grid, so each keeps the note's velocity, offsets and techniques (FR-B35). A half that is kept alone
    /// is the note shortened or moved later, with all its own settings.
    /// </summary>
    private static List<RollNoteChange> PiecesKept(RollNote note, long cutTick, long writtenCut, CutKeeps keeps)
    {
        long end = note.Start + note.SoundTicks;
        if (keeps == CutKeeps.Both)
        {
            return RollOperations.PiecesOf(note, [note.Start, cutTick, end], _ => writtenCut);
        }

        if (keeps == CutKeeps.Before)
        {
            return [RollOperationSupport.Resized(note, note.Start, cutTick, note.WrittenStart, writtenCut)];
        }

        var later = RollOperationSupport.Resized(note, cutTick, end, writtenCut, note.WrittenStart + note.WrittenTicks);
        return [later with { CurveFrom = (int)(cutTick - note.Start) }];
    }

    /// <summary>A thin mark at each cut, and the part that will be deleted drawn as erased.</summary>
    private List<RollGhost> CutGhosts()
    {
        var keeps = CutKeepsNow();
        var ghosts = new List<RollGhost>();
        foreach (var (note, tick) in CutsNow())
        {
            ghosts.Add(new RollGhost(tick, 1, note.Pitch, false));
            long end = note.Start + note.SoundTicks;
            if (keeps == CutKeeps.Before)
            {
                ghosts.Add(new RollGhost(tick, (int)(end - tick), note.Pitch, true));
            }
            else if (keeps == CutKeeps.After)
            {
                ghosts.Add(new RollGhost(note.Start, (int)(tick - note.Start), note.Pitch, true));
            }
        }

        return ghosts;
    }

    // ----- Brush -----

    /// <summary>The length of a new note (Pencil, double-click, Stamp, Brush): the grid step; the Editor's note length when the grid is free.</summary>
    private int NewNoteTicks => GridStepTicks > 0 ? GridStepTicks : Math.Max(MinimumTicks, PencilTicks);

    private void StartBrush()
    {
        clickKind = ClickKind.Brush;
        dragKind = pressedOnDrums || pressHit.Pitch < 0 ? DragKind.Forbidden : DragKind.Brush;
        brushCells.Clear();
        brushSeen.Clear();
        brushLastPitch = -1;
        pathFrom = boxAnchor;
        if (dragKind == DragKind.Brush)
        {
            PaintAlong(pressX, pressY);

            // The press cell is not heard yet: the first new cell of the drag is (a click is heard by its result).
            brushLastPitch = -1;
        }
    }

    /// <summary>Paints the cells under the straight path from the last point to this one. The path is sampled finely enough that no cell is missed.</summary>
    private void PaintAlong(double x, double y)
    {
        var (fromX, fromY) = PointOf(pathFrom);
        double distance = Math.Sqrt(Math.Pow(x - fromX, 2) + Math.Pow(y - fromY, 2));
        double ticksCrossed = Math.Abs(View.TickAt(x) - View.TickAt(fromX));
        int samplesBySize = (int)Math.Ceiling(distance / EraseSamplePixels);
        int samplesByCells = (int)Math.Ceiling(ticksCrossed / Math.Max(1, NewNoteTicks / 2));
        int samples = Math.Max(samplesBySize, samplesByCells);
        for (int sample = 0; sample <= samples; sample++)
        {
            double part = samples == 0 ? 1 : sample / (double)samples;
            double sampleX = fromX + ((x - fromX) * part);
            double sampleY = fromY + ((y - fromY) * part);
            AddBrushCell(View.TickAt(sampleX), BrushPitchAt(sampleY));
        }

        pathFrom = TickAndPitchAt(x, y);
    }

    /// <summary>The pitch of the row under the pointer, kept inside the roll while the pointer is above or below it (Scale lock applies).</summary>
    private int BrushPitchAt(double y) => Locked(Math.Clamp(View.PitchAt(y), 0, RollViewport.MaxPitch));

    /// <summary>The start of the grid cell the tick is in: the grid line at or before it (counted from the start of its bar).</summary>
    private long BrushCellStart(long tick)
    {
        long clamped = Math.Max(0, tick);
        return GridStepTicks > 0 ? RollGrid.SnapDown(Model.Time, clamped, ExactStepTicks) : clamped / NewNoteTicks * NewNoteTicks;
    }

    private void AddBrushCell(long tick, int pitch)
    {
        long start = BrushCellStart(tick);
        if (start >= Model.Time.SongEnd || !brushSeen.Add((start, pitch)))
        {
            return;
        }

        // A cell at the end of a bar is cut short so a brush note never crosses a bar line.
        int ticks = (int)Math.Min(NewNoteTicks, Model.Time.BarEnd(Model.Time.BarAt(start)) - start);
        if (ticks <= 0 || HasNoteInCell(start, ticks, pitch))
        {
            return;
        }

        brushCells.Add((start, ticks, pitch));
        if (pitch != brushLastPitch)
        {
            pitchesToHear = [pitch];
            brushLastPitch = pitch;
        }
    }

    /// <summary>True when a note of the pitch already sounds in the cell: the brush leaves that cell alone.</summary>
    private bool HasNoteInCell(long start, int ticks, int pitch)
    {
        long end = start + ticks;
        return Model.NotesIn(start, end, pitch, pitch)
            .Any(note => !note.IsFaint && note.Start < end && note.Start + RollOperationSupport.ReachTicks(note.WrittenTicks, note.SoundTicks) > start);
    }

    private RollEdit? BrushResult()
    {
        if (brushCells.Count == 0)
        {
            return null;
        }

        pitchesToHear = [brushCells[^1].Pitch];
        var notes = brushCells.Select(cell => new RollNoteChange(cell.Tick, cell.Ticks, cell.Ticks, cell.Pitch)).ToList();
        return Edit([], notes, notes.Count == 1 ? "Add note" : "Paint notes");
    }
}
