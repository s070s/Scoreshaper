using System.Windows;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>
/// The mouse rule of the panes under the music: a click counts only when the button goes down and up on the same spot (<see cref="SameSpotClick{T}"/>).
/// So the release that follows a press elsewhere (one that closed a drop-down list, say) changes nothing in the song.
/// </summary>
internal static class SameSpotMouse
{
    public static void Listen<T>(UIElement element, Func<Point, T?> spotUnder, Action<T> click) where T : struct
    {
        var pressed = new SameSpotClick<T>();
        element.MouseLeftButtonDown += (sender, eventArgs) =>
        {
            pressed.Press(spotUnder(eventArgs.GetPosition(element)));
            if (pressed.IsHeld)
            {
                // The release comes here even when the mouse has left the pane.
                element.CaptureMouse();
            }
        };
        element.MouseLeftButtonUp += (sender, eventArgs) =>
        {
            T? clicked = pressed.Release(spotUnder(eventArgs.GetPosition(element)));
            element.ReleaseMouseCapture();
            if (clicked is { } spot)
            {
                click(spot);
                eventArgs.Handled = true;
            }
        };
        element.LostMouseCapture += (sender, eventArgs) => pressed.Forget();
    }
}
