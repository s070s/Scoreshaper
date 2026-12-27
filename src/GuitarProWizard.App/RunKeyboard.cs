using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using GuitarProWizard.Core.Help;

namespace GuitarProWizard.App;

/// <summary>
/// The keyboard on the Start page around a run: the button that started it is switched off, so Stop run takes the keyboard, and after the
/// run the button gets it back.
/// </summary>
internal sealed class RunKeyboard(Window window, Button stopRun, Button process, UIElement results, Func<bool> isRunning)
{
    private UIElement? remembered;

    /// <summary>Call when a run starts, while the pressed button still has the keyboard.</summary>
    public void RunStarts()
    {
        remembered = Keyboard.FocusedElement is UIElement element && element != window ? element : null;
        if (remembered is null)
        {
            return;
        }

        // After layout: only then is it known which buttons the run switched off or hid.
        window.Dispatcher.BeginInvoke(DispatcherPriority.Input, MoveToStopRun);
    }

    /// <summary>Call when a run is over.</summary>
    public void RunEnded() =>
        // After layout too: the command of the button counts as running until its method has ended.
        window.Dispatcher.BeginInvoke(DispatcherPriority.Input, GiveBack);

    private void MoveToStopRun()
    {
        if (remembered is null || !isRunning())
        {
            return;
        }

        bool isKeyDown = Keyboard.IsKeyDown(Key.Enter) || Keyboard.IsKeyDown(Key.Space);
        if (GoneButtonFocus.StopRunTakesIt(remembered.IsVisible, remembered.IsEnabled, isKeyDown))
        {
            stopRun.Focus();
        }
        else if (isKeyDown)
        {
            // Enter that is held a little longer would press Stop run at once, so this waits until the key is up.
            window.PreviewKeyUp += OnKeyUp;
        }
    }

    private void OnKeyUp(object sender, KeyEventArgs eventArgs)
    {
        window.PreviewKeyUp -= OnKeyUp;
        window.Dispatcher.BeginInvoke(DispatcherPriority.Input, MoveToStopRun);
    }

    private void GiveBack()
    {
        window.PreviewKeyUp -= OnKeyUp;
        bool isWaitingThere = stopRun.IsKeyboardFocused || ReferenceEquals(Keyboard.FocusedElement, window);
        UIElement? element = remembered;
        remembered = null;
        if (!isWaitingThere || (element is null && !stopRun.IsKeyboardFocused))
        {
            return;
        }

        switch (GoneButtonFocus.AfterRun(element is { IsVisible: true }, element is { IsEnabled: true }, process is { IsVisible: true, IsEnabled: true }))
        {
            case RunReturn.Remembered:
                element!.Focus();
                break;
            case RunReturn.Process:
                process.Focus();
                break;
            default:
                results.Focus();
                break;
        }
    }
}
