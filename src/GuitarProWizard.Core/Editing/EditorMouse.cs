using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What mouse presses and drags do on the drawn music: a click puts the cursor on what it found and selects the chord
/// (each further click on the same spot the next note; Ctrl adds or removes); a drag selects the range of beats from the
/// press to the pointer; Alt and a drag selects the notes inside a box. Points are pixels in the window's bitmap.
/// </summary>
public sealed class EditorMouse(EditorScreen screen)
{
    private const double DragStartPixels = 4;

    private Hit? pressed;
    private (double X, double Y) pressPoint;
    private bool isAdding;
    private bool isBox;
    private bool isDragging;

    /// <summary>The rectangle being dragged for a box selection, for drawing; null otherwise.</summary>
    public SpotBox? DragBox { get; private set; }

    public void Press(double x, double y, bool add, bool box)
    {
        pressed = screen.HitAt(x, y);
        pressPoint = (x, y);
        isAdding = add;
        isBox = box;
        isDragging = false;
        if (pressed is null)
        {
            return;
        }

        if (pressed.Beat.Voice.Index == 0)
        {
            screen.Cursor.MoveTo(pressed.Beat, pressed.Kind, pressed.StringNumber, pressed.Pitch);
        }

        if (box)
        {
            return;
        }

        if (add)
        {
            screen.Selection.Toggle(pressed.Beat, pressed.Note);
        }
        else if (pressed.Note is null)
        {
            screen.Selection.Clear();
        }
        else
        {
            screen.Selection.StepThroughChord(pressed.Beat);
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

        if (isBox)
        {
            var box = new SpotBox(Math.Min(x, pressPoint.X), Math.Min(y, pressPoint.Y), Math.Abs(x - pressPoint.X), Math.Abs(y - pressPoint.Y));
            DragBox = box;
            screen.Selection.SelectNotes(NotesInside(box), isAdding);
            return;
        }

        var target = screen.HitAt(x, y);
        if (target is not null)
        {
            screen.Selection.SelectRange(pressed!.Beat, target.Beat);
        }
    }

    public void Release()
    {
        pressed = null;
        isDragging = false;
        DragBox = null;
    }

    private List<Note> NotesInside(SpotBox box)
    {
        double scale = screen.Zoom * screen.PixelScale;
        var notes = new List<Note>();
        foreach (var spot in screen.Placed)
        {
            var local = new SpotBox(box.X - spot.X, box.Y - spot.Y, box.Width, box.Height);
            notes.AddRange(HitTest.Inside(spot.Line, local, scale).Notes);
        }

        return notes;
    }
}
