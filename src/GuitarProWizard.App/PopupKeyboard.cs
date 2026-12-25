using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace GuitarProWizard.App;

/// <summary>
/// The keyboard of a small box that drops from a button. A pop-up is outside the window's Tab order, so the keyboard moves in when the
/// box opens; Esc closes it, and a closed box gives the keyboard back.
/// </summary>
internal static class PopupKeyboard
{
    public static void Watch(Popup popup, Action giveBack)
    {
        popup.Opened += (_, _) => popup.Dispatcher.BeginInvoke(DispatcherPriority.Input, () => MoveIn(popup));
        popup.Closed += (_, _) => GiveBack(popup, giveBack);
        popup.Child.PreviewKeyDown += (_, eventArgs) => CloseOnEscape(popup, eventArgs);
    }

    private static void MoveIn(Popup popup)
    {
        var box = (UIElement)popup.Child;
        if (!popup.IsOpen || box.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)))
        {
            return;
        }

        // Every button of the box is off: the box itself takes the keyboard, so Esc still closes it.
        box.Focusable = true;
        box.Focus();
    }

    private static void CloseOnEscape(Popup popup, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == Key.Escape)
        {
            popup.IsOpen = false;
            eventArgs.Handled = true;
        }
    }

    /// <summary>Only a keyboard that was in the box or is nowhere comes back; a click somewhere else keeps it where the user clicked.</summary>
    private static void GiveBack(Popup popup, Action giveBack)
    {
        bool wasClickedAway = Mouse.LeftButton == MouseButtonState.Pressed && !popup.Child.IsMouseOver;
        bool isInBoxOrNowhere = popup.Child.IsKeyboardFocusWithin || Keyboard.FocusedElement is null;
        if (wasClickedAway || !isInBoxOrNowhere)
        {
            return;
        }

        // A button pressed with Enter or Space: the keyboard comes back when the key is up, or a repeating Enter would work there.
        bool isKeyHeld = Keyboard.IsKeyDown(Key.Enter) || Keyboard.IsKeyDown(Key.Space);
        if (isKeyHeld && Window.GetWindow(popup) is { } window)
        {
            GiveBackWhenTheKeyIsUp(window, giveBack);
            return;
        }

        giveBack();
    }

    private static void GiveBackWhenTheKeyIsUp(Window window, Action giveBack)
    {
        void OnKeyUp(object sender, KeyEventArgs eventArgs)
        {
            window.PreviewKeyUp -= OnKeyUp;
            window.Dispatcher.BeginInvoke(DispatcherPriority.Input, giveBack);
        }

        window.PreviewKeyUp += OnKeyUp;
    }
}
