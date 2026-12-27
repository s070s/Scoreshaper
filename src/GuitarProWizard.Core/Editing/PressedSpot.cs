namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Where a press on a drawn area counts. The area can slide in the window while the pointer stays where it is (a message line comes or
/// goes above the music), so the second press of a double-click counts at the point of the first one, and a drag starts only when the
/// pointer has moved in the window. Points are in the area's own units; the area's place is that of its top left corner in the window.
/// </summary>
public sealed class PressedSpot
{
    private (double X, double Y) firstArea;
    private (double X, double Y) firstPoint;
    private (double X, double Y) pressInWindow;
    private (double X, double Y) slide;
    private bool hasMoved;

    public (double X, double Y) Press((double X, double Y) point, (double X, double Y) area, bool isRepeat)
    {
        hasMoved = false;
        slide = default;
        pressInWindow = (area.X + point.X, area.Y + point.Y);
        if (!isRepeat)
        {
            firstArea = area;
            firstPoint = point;
        }
        else if (area != firstArea)
        {
            slide = (firstPoint.X - point.X, firstPoint.Y - point.Y);
        }

        return At(point);
    }

    /// <summary>The point of the area that a later move or the release of the same press stands for.</summary>
    public (double X, double Y) At((double X, double Y) point) => (point.X + slide.X, point.Y + slide.Y);

    /// <summary>True once the pointer has moved by the drag distance in the window since the press.</summary>
    public bool HasMoved((double X, double Y) point, (double X, double Y) area)
    {
        double distance = Math.Abs(area.X + point.X - pressInWindow.X) + Math.Abs(area.Y + point.Y - pressInWindow.Y);
        hasMoved = hasMoved || distance >= EditorMouse.DragStartPixels;
        return hasMoved;
    }

    /// <summary>The button was let go: a move without a button stands for itself again.</summary>
    public void Release() => slide = default;
}
