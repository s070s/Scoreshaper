using System.Windows;
using System.Windows.Input;

namespace GuitarProWizard.App;

/// <summary>Enter in a name box beside a Save or New button does what that button does, not what the window's default button does.</summary>
internal static class EnterInNameBox
{
    public static void Runs(UIElement box, Action act) => box.KeyDown += (_, eventArgs) =>
    {
        if (eventArgs.Key != Key.Enter)
        {
            return;
        }

        eventArgs.Handled = true;
        act();
    };
}
