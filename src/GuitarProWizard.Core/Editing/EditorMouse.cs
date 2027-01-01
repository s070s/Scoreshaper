using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What mouse presses and drags do on the drawn music: a click puts the cursor on what it found and selects the note or rest
/// (a second click on it the whole chord; Ctrl adds or removes; Shift selects from the cursor to the clicked beat); the second
/// press of a double-click changes nothing; a drag selects the range of beats from the press to the pointer once it reaches another beat; Alt and a drag selects the notes inside a box. The mode switch
/// (<see cref="Selection.Mode"/>) makes a click, a range or a box join the old selection (Add) or leave it (Subtract) instead of replacing it;
/// Ctrl and Shift keep their meaning in every mode. Points are pixels in the window's bitmap.
/// </summary>
public sealed class EditorMouse(EditorScreen screen)
{
    internal const double DragStartPixels = 4;

    private Hit? pressed;
    private (double X, double Y) pressPoint;
    private bool isAdding;
    private bool isBox;
    private bool isDragging;
    private bool hasLeftBeat;
    private List<SelectedItem> selectedBefore = [];
    private BeatPosition? anchorBefore;

    /// <summary>The rectangle being dragged for a box selection, for drawing; null otherwise.</summary>
    public SpotBox? DragBox { get; private set; }

    /// <summary>True from a press until the button is let go (or the mouse is taken away): the window does not turn the page meanwhile.</summary>
    public bool IsPressed { get; private set; }

    /// <param name="extend">Shift: the selection runs from the beat the cursor was on to the clicked beat (as Shift and an arrow do).</param>
    /// <param name="isRepeat">The second press of a double-click: the cursor moves, the selection stays as the first press left it.</param>
    public void Press(double x, double y, bool add, bool box, bool extend = false, bool isRepeat = false)
    {
        IsPressed = true;
        var cursorBeatBefore = screen.Cursor.CurrentBeat;
        selectedBefore = screen.Selection.Items.ToList();
        anchorBefore = screen.Selection.Anchor;
        pressed = screen.HitAt(x, y);
        pressPoint = (x, y);
        isAdding = add;
        isBox = box;
        isDragging = false;
        hasLeftBeat = false;
        if (pressed is null)
        {
            return;
        }

        screen.Cursor.MoveToHit(pressed);

        if (box || isRepeat)
        {
            return;
        }

        if (extend && cursorBeatBefore is not null)
        {
            ExtendSelection(cursorBeatBefore, pressed.Beat);
        }
        else if (add)
        {
            screen.Selection.Toggle(pressed.Beat, pressed.Note);
        }
        else if (screen.Selection.Mode != SelectionMode.New)
        {
            var clicked = new SelectedItem(BeatPosition.Of(pressed.Beat), pressed.Note is null ? null : Selection.NoteKey(pressed.Note));
            screen.Selection.CombineByMode(screen.Score, [clicked]);
        }
        else if (pressed.Note is null && pressed.Beat is { Notes.Count: 0, IsEmpty: false })
        {
            screen.Selection.SelectBeat(pressed.Beat);
        }
        else if (pressed.Note is null)
        {
            screen.Selection.Clear();
        }
        else
        {
            screen.Selection.ClickNote(pressed.Note);
        }
    }

    /// <summary>The pointer moved with the button down: grows the range or the box.</summary>
    public void Drag(double x, double y)
    {
        isDragging = isDragging || (pressed is not null && Math.Abs(x - pressPoint.X) + Math.Abs(y - pressPoint.Y) >= DragStartPixels);
        if (!isDragging)
        {
            return;
        }

        if (isAdding && !isBox)
        {
            // A hand that moves a little during Ctrl and a click keeps the click.
            if (!IsBoxBegun(x, y))
            {
                return;
            }

            // Ctrl and a drag draws a box here too, as in the piano roll: it takes back the toggle of the press, then adds what the box holds.
            isBox = true;
            screen.Selection.Restore(selectedBefore, anchorBefore);
        }

        if (isBox)
        {
            var box = new SpotBox(Math.Min(x, pressPoint.X), Math.Min(y, pressPoint.Y), Math.Abs(x - pressPoint.X), Math.Abs(y - pressPoint.Y));
            DragBox = box;
            SelectBox(NotesInside(box));
            return;
        }

        // A small move inside the pressed beat is still a click: the selection grows only once the pointer reaches another beat.
        var target = screen.HitAt(x, y);
        hasLeftBeat = hasLeftBeat || (target is not null && target.Beat != pressed!.Beat);
        if (target is not null && hasLeftBeat)
        {
            SelectDraggedRange(pressed!.Beat, target.Beat);
        }
    }

    /// <summary>The Ctrl box begins after the Windows drag distance in one direction, in scaled units, and outside the pressed note.</summary>
    private bool IsBoxBegun(double x, double y)
    {
        double farthest = Math.Max(Math.Abs(x - pressPoint.X), Math.Abs(y - pressPoint.Y));
        bool isOnPressedNote = pressed!.Note is not null && screen.HitAt(x, y)?.Note == pressed.Note;
        return farthest >= DragStartPixels * screen.PixelScale && !isOnPressedNote;
    }

    public void Release()
    {
        IsPressed = false;
        pressed = null;
        isDragging = false;
        DragBox = null;
    }

    /// <summary>The range from the press to the pointer: it replaces the selection (New), or joins what was selected before the press (Add) or leaves it (Subtract).</summary>
    private void SelectDraggedRange(Beat from, Beat to)
    {
        var selection = screen.Selection;
        if (selection.Mode == SelectionMode.New)
        {
            selection.SelectRange(from, to, screen.ShownTracks);
            return;
        }

        var range = new Selection { LockedVoice = selection.LockedVoice };
        range.SelectRange(from, to, screen.ShownTracks);
        selection.Restore(selectedBefore, anchorBefore);
        selection.CombineByMode(screen.Score, range.Items);
    }

    /// <summary>The box: Ctrl always adds; else the mode says. The old selection is the one from before the press, so a smaller box gives back what it no longer holds.</summary>
    private void SelectBox(List<Note> notes)
    {
        var selection = screen.Selection;
        var combine = isAdding ? SelectionCombine.Add : selection.ModeCombine;
        if (combine == SelectionCombine.Replace)
        {
            selection.SelectNotes(notes);
            return;
        }

        selection.Restore(selectedBefore, anchorBefore);
        selection.Combine(screen.Score, notes.Select(note => new SelectedItem(BeatPosition.Of(note.Beat), Selection.NoteKey(note))).ToList(), combine);
    }

    private void ExtendSelection(Beat cursorBeat, Beat target)
    {
        if (screen.Selection.IsEmpty)
        {
            screen.Selection.SelectBeat(cursorBeat);
        }

        screen.Selection.ExtendTo(target, screen.ShownTracks);
    }

    private List<Note> NotesInside(SpotBox box)
    {
        double scale = screen.DrawScale;
        var notes = new List<Note>();
        var beats = new List<Beat>();
        foreach (var spot in screen.Placed)
        {
            var local = new SpotBox(box.X - spot.X, box.Y - spot.Y, box.Width, box.Height);
            var area = HitTest.Inside(spot.Line, local, scale);
            notes.AddRange(area.Notes);
            beats.AddRange(area.Beats);
        }

        // The voice lock is decided for the whole box, not line by line.
        var taken = screen.Selection.Takeable(beats.Concat(notes.Select(note => note.Beat))).ToHashSet();
        return notes.Where(note => taken.Contains(note.Beat)).ToList();
    }
}
