namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>What a finished gesture asks for: the result of a click or a drag, as one <see cref="RollAction"/>.</summary>
public sealed partial class RollGestures
{
    /// <summary>True when ticks snap to the grid: always on a drum staff (BR-GC15), else unless Snap is off or Alt is held.</summary>
    private bool SnapsNow => (pressedRows is not null || (Snaps && !modifiers.HasFlag(RollModifiers.Alt))) && GridStepTicks > 0 && Model.Time.BarCount > 0;

    /// <summary>The tick on the grid (steps counted from the start of the tick's bar), rounded down or to the nearest step; Alt or Snap off keeps the tick.</summary>
    private long SnapTick(long tick, bool roundToNearest, bool allowsPastEnd = false)
    {
        if (!SnapsNow)
        {
            return Math.Max(0, tick);
        }

        return roundToNearest ? RollGrid.Snap(Model.Time, tick, ExactStepTicks, allowsPastEnd) : RollGrid.SnapDown(Model.Time, tick, ExactStepTicks);
    }

    /// <summary>The nearest grid tick whether snapping is on or not; the tick itself when the song has no grid to speak of.</summary>
    private long GridTick(long tick)
    {
        bool hasGrid = GridStepTicks > 0 && Model.Time.BarCount > 0;
        return hasGrid ? RollGrid.Snap(Model.Time, tick, ExactStepTicks) : Math.Max(0, tick);
    }

    private RollAction? DragResult() => dragKind switch
    {
        DragKind.Box => new RollSelect(NotesInBox(), modifiers.HasFlag(RollModifiers.Shift) ? SelectionMode.Add : SelectionMode.New),
        DragKind.Erase => EraseResult(),
        DragKind.NewNote => AddNoteResult(draftStart, draftTicks),
        DragKind.Paint => PaintResult(),
        DragKind.Cut => CutResult(),
        DragKind.Brush => BrushResult(),
        DragKind.CurvePoint => CurveMoveResult(),
        DragKind.Vibrato => VibratoResult(),
        DragKind.Move => MoveResult(),
        DragKind.Stamp => StampResult(),
        DragKind.ResizeStart or DragKind.ResizeEnd => ResizeResult(),
        _ => null,
    };

    private RollAction? ClickResult()
    {
        var note = pressHit.Note;
        switch (clickKind)
        {
            case ClickKind.Stamp:
                return StampResult();
            case ClickKind.Cut:
                return CutResult();
            case ClickKind.Brush:
                return BrushResult();
            case ClickKind.CurvePoint:
                return CurveDeleteResult(needsDoubleClick: true);
            case ClickKind.CurveDelete:
                return CurveDeleteResult(needsDoubleClick: false);
            case ClickKind.CurveAdd:
                return CurveAddResult();
            case ClickKind.Menu:
                return note is null ? new RollOpenEmptyMenu() : new RollOpenNoteMenu(note.Item);
            case ClickKind.CtrlNote when note is not null:
                return ToggleResult(note);
            case ClickKind.Note when note is not null:
                return NoteClickResult(note);
            case ClickKind.Empty:
                return EmptyClickResult();
            default:
                return null;
        }
    }

    private RollAction? NoteClickResult(RollNote note)
    {
        if (pressClickCount > 2)
        {
            return null;
        }

        if (pressClickCount == 1 && IsDrumHitToggle())
        {
            return Edit([note.Item], [], "Remove hit");
        }

        if (pressClickCount == 2)
        {
            return SelectPitchInBarResult(note);
        }

        return modifiers.HasFlag(RollModifiers.Shift) ? ToggleResult(note) : new RollSelect([note.Item], SelectionMode.New);
    }

    /// <summary>Shift+click and Ctrl+click: a selected note leaves the selection, any other joins it (FR-D02, FR-D03).</summary>
    private RollSelect ToggleResult(RollNote note) =>
        new([note.Item], Selection.Contains(note.Item) ? SelectionMode.Subtract : SelectionMode.Add);

    /// <summary>A double-click on a note selects every note of its pitch in its bar (BR-GE13).</summary>
    private RollSelect SelectPitchInBarResult(RollNote note)
    {
        var sameInBar = Model.NotesInBar(note.Position.Bar).Where(other => !other.IsFaint && other.Pitch == note.Pitch);
        return new RollSelect(sameInBar.Select(other => other.Item).ToList(), SelectionMode.New);
    }

    /// <summary>
    /// A double-click on empty space adds a note in any tool (BR-GE12); the second click of a double-click never adds when the first one
    /// already changed the song (BR-GL22).
    /// </summary>
    private RollAction? EmptyClickResult()
    {
        if (pressClickCount > 2)
        {
            return null;
        }

        bool isDrumHit = pressedRows is not null;
        if (pressClickCount == 2)
        {
            return previousClickEdited ? null : AddNoteResult(SnapTick(anchorTick, roundToNearest: isDrumHit, allowsPastEnd: isDrumHit), NewNoteTicks);
        }

        if (pressedTool == RollTool.Pencil)
        {
            return AddNoteResult(SnapTick(anchorTick, roundToNearest: isDrumHit, allowsPastEnd: isDrumHit), NewNoteTicks);
        }

        bool keepsSelection = pressedTool is not (RollTool.Select or RollTool.Point) || modifiers.HasFlag(RollModifiers.Shift);
        return keepsSelection ? null : new RollClearSelection();
    }

    // ----- Edits -----

    private RollEdit Edit(IReadOnlyList<SelectedItem> removals, IReadOnlyList<RollNoteChange> additions, string description, bool addsBarsAtEnd = false, string leftOut = "") =>
        new(new RollChangeCommand(pressedTrack, pressedStaff, pressedVoice, removals, additions, description, SnapsNow ? GridStepTicks : 0, TripletGrid, addsBarsAtEnd))
        {
            LeftOut = leftOut,
        };

    private RollAction? AddNoteResult(long start, int ticks)
    {
        if (pressedOnDrums)
        {
            return DrumHitResult(start);
        }

        if (anchorPitch < 0)
        {
            return null;
        }

        int length = Math.Max(MinimumTicks, ticks);
        int pitch = Locked(anchorPitch);
        if (Model.HasNoteWrittenAt(start, pitch))
        {
            return new RollMessage(RollKeyEdits.NoteIsThere);
        }

        pitchesToHear = [pitch];
        // Drawing after the last bar adds the empty bars the note needs, in the same undo step (FR-A21).
        return Edit([], [new RollNoteChange(start, length, length, pitch)], "Add note", addsBarsAtEnd: true);
    }

    private RollEdit? EraseResult()
    {
        if (erased.Count == 0)
        {
            return null;
        }

        return Edit(erased.Select(note => note.Item).ToList(), [], "Erase notes");
    }

    private RollAction? MoveResult()
    {
        bool isCopy = modifiers.HasFlag(RollModifiers.Shift);
        if (moveTicks == 0 && movePitch == 0)
        {
            // A drag that ends where it began is no click on a drum hit: that would remove it.
            return isCopy || IsDrumHitToggle() ? null : TakenBackResult();
        }

        // A copy straight up or down would lay a second muted note on the old one, which keeps its place.
        List<RollNote> moved = isCopy && moveTicks == 0 ? [.. movingNotes.Where(note => !note.IsMuted)] : movingNotes;
        var strings = KeptStrings([.. moved.Select(note => (note, MovedPitch(note, movePitch)))], Model.HighestFret);
        var writtenStarts = WrittenStartsAfterMove();
        var additions = moved.Select((note, index) => MovedNote(note, strings[index], writtenStarts[note.WrittenStart])).ToList();
        var removals = isCopy ? [] : moved.Select(note => note.Item).ToList();
        return Edit(removals, additions, isCopy ? "Copy notes" : "Move notes");
    }

    /// <summary>Where the moved notes are written, by their old written start. With snapping off a late note can be dragged back onto its beat.</summary>
    private Dictionary<long, long> WrittenStartsAfterMove() => SnapsNow
        ? movingNotes.Select(note => note.WrittenStart).Distinct().ToDictionary(start => start, start => start + moveTicks)
        : RollOperationSupport.MovedWrittenStarts([.. movingNotes], moveTicks);

    /// <summary>The note after the move, on the string it keeps (null = the fret choice picks one).</summary>
    private RollNoteChange MovedNote(RollNote note, int? keptString, long writtenStart)
    {
        int pitch = MovedPitch(note, movePitch);
        return new RollNoteChange(note.Start + moveTicks, note.WrittenTicks, note.SoundTicks, pitch, note.Item, keptString, WrittenStart: writtenStart)
        {
            IsStringKept = keptString is not null,
        };
    }

    /// <summary>
    /// The string each moved note keeps, in the order given (null = the fret choice picks one). When one note of a chord needs the fret choice, every moved
    /// note of that chord gets it, so the choice can share the strings among them; a harmonic whose pitch stays keeps its own, or it would become a plain note.
    /// </summary>
    internal static int?[] KeptStrings(IReadOnlyList<(RollNote Note, int NewPitch)> moved, int highestFret)
    {
        var chosenTogether = moved.Where(entry => StringFor(entry.Note, entry.NewPitch, highestFret) is null).Select(entry => entry.Note.WrittenStart).ToHashSet();
        return [.. moved.Select(entry => IsChosenWithItsChord(entry.Note, entry.NewPitch, chosenTogether) ? null : StringFor(entry.Note, entry.NewPitch, highestFret))];
    }

    private static bool IsChosenWithItsChord(RollNote note, int newPitch, HashSet<long> chosenTogether) =>
        chosenTogether.Contains(note.WrittenStart) && !(note.IsHarmonic && note.Pitch == newPitch);

    /// <summary>The string a moved note keeps: its own when the new pitch is a fret of it, else null.</summary>
    private static int? StringFor(RollNote note, int newPitch, int highestFret)
    {
        if (note.StringNumber is null || note.Fret is null)
        {
            return null;
        }

        // A harmonic sounds far above its fret: at another pitch it becomes a plain note, on whichever string can play that.
        if (note.IsHarmonic)
        {
            return newPitch == note.Pitch ? note.StringNumber : null;
        }

        int openStringPitch = note.Pitch - note.Fret.Value;
        int newFret = newPitch - openStringPitch;
        return newFret >= 0 && newFret <= highestFret ? note.StringNumber : null;
    }

    /// <summary>A drag that changed nothing: a selected note keeps the whole selection, another one is selected as by a click.</summary>
    private RollAction? TakenBackResult() => pressHit.Note is { } note && Selection.Contains(note.Item) ? null : ClickResult();

    private RollAction? ResizeResult()
    {
        var note = pressHit.Note!;
        if (draftStart == note.Start && draftTicks == note.SoundTicks)
        {
            return TakenBackResult();
        }

        var resized = new RollNoteChange(draftStart, draftWrittenTicks, draftTicks, note.Pitch, note.Item, note.StringNumber, WrittenStart: draftWrittenStart);
        return Edit([note.Item], [resized], "Resize note");
    }

    // ----- Box -----

    /// <summary>The notes of the edited voice whose drawn rectangle touches the box (FR-D01, FR-D04).</summary>
    private List<SelectedItem> NotesInBox()
    {
        if (box is not { } area)
        {
            return [];
        }

        var (x, y, width, height) = area;
        double reach = pressedRows is null ? RollHitTest.MinNoteWidth : RollHitTest.DrumHitWidth(View);
        long fromTick = View.TickAt(x - reach);
        long toTick = View.TickAt(x + width + 1 + (pressedRows is null ? 0 : reach));
        var inRows = pressedRows is { } rows ? rows.SoundsBetween(View.ValueAt(y + height), View.ValueAt(y)) : null;
        int highPitch = pressedRows is null ? Math.Clamp(View.PitchAt(y), 0, RollViewport.MaxPitch) : int.MaxValue;
        int lowPitch = pressedRows is null ? Math.Clamp(View.PitchAt(y + height), 0, RollViewport.MaxPitch) : int.MinValue;
        return Model.NotesIn(fromTick, toTick, lowPitch, highPitch)
            .Where(note => !note.IsFaint && (inRows is null || inRows.Contains(note.Pitch)) && IsOnAShownRow(note) && TouchesBox(note, x, width))
            .Select(note => note.Item)
            .ToList();
    }

    /// <summary>With folded rows (FR-I10) a note outside the scale has no row: it is hidden, so a box over the rows around it does not take it. Drum rows are checked by their sounds.</summary>
    private bool IsOnAShownRow(RollNote note) => pressedRows is not null || View.ValueOf(note.Pitch) >= 0;

    private bool TouchesBox(RollNote note, double boxX, double boxWidth)
    {
        double left = RollHitTest.DrawnLeft(View, note);
        double right = left + RollHitTest.DrawnWidth(View, note);
        return left <= boxX + boxWidth && right >= boxX;
    }
}
