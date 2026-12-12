namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>What a finished gesture asks for: the result of a click or a drag, as one <see cref="RollAction"/>.</summary>
public sealed partial class RollGestures
{
    private bool SnapsNow => Snaps && !modifiers.HasFlag(RollModifiers.Alt) && GridStepTicks > 0 && Model.Time.BarCount > 0;

    /// <summary>The tick on the grid (steps counted from the start of the tick's bar), rounded down or to the nearest step; Alt or Snap off keeps the tick.</summary>
    private long SnapTick(long tick, bool roundToNearest)
    {
        if (!SnapsNow)
        {
            return Math.Max(0, tick);
        }

        return roundToNearest ? RollGrid.Snap(Model.Time, tick, GridStepTicks) : RollGrid.SnapDown(Model.Time, tick, GridStepTicks);
    }

    private RollAction? DragResult() => dragKind switch
    {
        DragKind.Box => new RollSelect(NotesInBox(), modifiers.HasFlag(RollModifiers.Shift) ? SelectionMode.Add : SelectionMode.New),
        DragKind.Erase => EraseResult(),
        DragKind.NewNote => AddNoteResult(draftStart, draftTicks),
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

    private RollSelect? NoteClickResult(RollNote note)
    {
        if (pressClickCount > 2)
        {
            return null;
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

        if (pressClickCount == 2)
        {
            return previousClickEdited ? null : AddNoteResult(SnapTick(anchorTick, roundToNearest: false), PencilTicks);
        }

        if (pressedTool == RollTool.Pencil)
        {
            return AddNoteResult(SnapTick(anchorTick, roundToNearest: false), PencilTicks);
        }

        bool keepsSelection = pressedTool != RollTool.Select || modifiers.HasFlag(RollModifiers.Shift);
        return keepsSelection ? null : new RollClearSelection();
    }

    // ----- Edits -----

    private RollEdit Edit(IReadOnlyList<SelectedItem> removals, IReadOnlyList<RollNoteChange> additions, string description) =>
        new(new RollChangeCommand(pressedTrack, pressedStaff, pressedVoice, removals, additions, description, SnapsNow ? GridStepTicks : 0, TripletGrid));

    private RollEdit? AddNoteResult(long start, int ticks)
    {
        if (pressedOnDrums)
        {
            return null;
        }

        int length = Math.Max(MinimumTicks, ticks);
        int pitch = Locked(anchorPitch);
        pitchesToHear = [pitch];
        return Edit([], [new RollNoteChange(start, length, length, pitch)], "Add note");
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
            return isCopy ? null : ClickResult();
        }

        var additions = movingNotes.Select(MovedNote).ToList();
        var removals = isCopy ? [] : movingNotes.Select(note => note.Item).ToList();
        return Edit(removals, additions, isCopy ? "Copy notes" : "Move notes");
    }

    /// <summary>The note after the move; it keeps its string when the new pitch fits on it, else the fret choice picks one.</summary>
    private RollNoteChange MovedNote(RollNote note)
    {
        int pitch = MovedPitch(note, movePitch);
        return new RollNoteChange(note.Start + moveTicks, note.WrittenTicks, note.SoundTicks, pitch, note.Item, StringFor(note, pitch));
    }

    /// <summary>The string a moved note keeps: its own when the new pitch is a fret of it (0 to 24), else null and the fret choice picks one.</summary>
    internal static int? StringFor(RollNote note, int newPitch)
    {
        if (note.StringNumber is null || note.Fret is null)
        {
            return null;
        }

        int openStringPitch = note.Pitch - note.Fret.Value;
        int newFret = newPitch - openStringPitch;
        return newFret is >= 0 and <= MaxFret ? note.StringNumber : null;
    }

    private RollAction? ResizeResult()
    {
        var note = pressHit.Note!;
        if (draftStart == note.Start && draftTicks == note.SoundTicks)
        {
            return ClickResult();
        }

        var resized = new RollNoteChange(draftStart, draftTicks, draftTicks, note.Pitch, note.Item, note.StringNumber);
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
        long fromTick = View.TickAt(x - RollHitTest.MinNoteWidth);
        long toTick = View.TickAt(x + width + 1);
        int highPitch = Math.Clamp(View.PitchAt(y), 0, RollViewport.MaxPitch);
        int lowPitch = Math.Clamp(View.PitchAt(y + height), 0, RollViewport.MaxPitch);
        return Model.NotesIn(fromTick, toTick, lowPitch, highPitch)
            .Where(note => !note.IsFaint && TouchesBox(note, x, width))
            .Select(note => note.Item)
            .ToList();
    }

    private bool TouchesBox(RollNote note, double boxX, double boxWidth)
    {
        double left = View.XOf(note.Start);
        double right = left + Math.Max(RollHitTest.MinNoteWidth, note.SoundTicks * View.PixelsPerTick);
        return left <= boxX + boxWidth && right >= boxX;
    }
}
