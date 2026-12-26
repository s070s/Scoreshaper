using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>
/// The Windows text cursor, kept at the cursor of the music so the Magnifier and other aids follow it: the music's cursor is only a drawing.
/// It is never shown. One caret for the window, owned by the element that set it last.
/// </summary>
internal static class SystemCaret
{
    private static Visual? owner;
    private static SpotBox shown;

    /// <summary>Puts the caret on the box (pixels of the element) while the element has the keyboard; otherwise takes its caret away.</summary>
    public static void Follow(Visual element, SpotBox? box, bool hasKeyboard)
    {
        if (!hasKeyboard || box is not { } cursor || PresentationSource.FromVisual(element) is not HwndSource window)
        {
            Release(element);
            return;
        }

        var origin = element.TransformToAncestor(window.RootVisual).Transform(new Point());
        var place = EditorOverlay.InWindowPixels(cursor, origin.X, origin.Y, VisualTreeHelper.GetDpi(element).DpiScaleX);
        if (ReferenceEquals(owner, element) && place == shown)
        {
            return;
        }

        // A new caret each time: the size of the box changes from spot to spot.
        DestroyCaret();
        owner = null;
        if (CreateCaret(window.Handle, IntPtr.Zero, (int)place.Width, (int)place.Height) && SetCaretPos((int)place.X, (int)place.Y))
        {
            owner = element;
            shown = place;
        }
    }

    public static void Release(Visual element)
    {
        if (!ReferenceEquals(owner, element))
        {
            return;
        }

        DestroyCaret();
        owner = null;
    }

    [DllImport("user32.dll")]
    private static extern bool CreateCaret(IntPtr window, IntPtr bitmap, int width, int height);

    [DllImport("user32.dll")]
    private static extern bool SetCaretPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern bool DestroyCaret();
}
