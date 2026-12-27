using System.Windows;
using System.Windows.Threading;

namespace GuitarProWizard.App;

/// <summary>
/// What every drop of files does. Windows leaves the keyboard with the program the files came from, and that program waits until the drop call
/// returns: so the window comes to the front at once, and the work (opening, asking, adding) runs after the call.
/// </summary>
internal static class AfterDrop
{
    public static void Run(DependencyObject place, Action focus, Action work)
    {
        var window = Window.GetWindow(place);
        window?.Activate();
        place.Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            window?.Activate();
            focus();
            work();
        });
    }
}
