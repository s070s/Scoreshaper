using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>Remembers what had the keyboard before a page covered it, and gives the keyboard back when that page closes.</summary>
internal sealed class ReturnPlace(Func<UIElement> fallback)
{
    private IInputElement? remembered;

    public void Remember() => remembered = Keyboard.FocusedElement;

    public void GiveBack(bool closedForArea)
    {
        var element = remembered as UIElement;
        remembered = null;
        // Background: after the layout pass, and after a page that shows again has placed its own keyboard.
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => Focus(element, closedForArea));
    }

    private void Focus(UIElement? element, bool closedForArea)
    {
        bool isShown = element is { IsVisible: true, IsEnabled: true };
        switch (KeyboardReturn.AfterClosed(closedForArea, isShown))
        {
            case ReturnKeyboard.Remembered:
                element!.Focus();
                break;
            case ReturnKeyboard.Fallback:
                fallback().Focus();
                break;
        }
    }
}
