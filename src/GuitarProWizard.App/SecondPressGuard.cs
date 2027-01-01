using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using GuitarProWizard.Core.Help;

namespace GuitarProWizard.App;

/// <summary>One rule for every window (<see cref="SecondPress"/>): a swallowed press is swallowed together with its release.</summary>
public static class SecondPressGuard
{
    /// <summary>Set on a button that stays in place while what it acts on changes: the second press of a double click does nothing there.</summary>
    public static readonly DependencyProperty IsIgnoredProperty = DependencyProperty.RegisterAttached(
        "IsIgnored", typeof(bool), typeof(SecondPressGuard), new PropertyMetadata(false));

    private static ButtonBase? firstButton;
    private static int firstTime;
    private static Point firstPlace;
    private static bool isSwallowing;

    public static bool GetIsIgnored(DependencyObject button) => (bool)button.GetValue(IsIgnoredProperty);

    public static void SetIsIgnored(DependencyObject button, bool value) => button.SetValue(IsIgnoredProperty, value);

    public static void Register()
    {
        EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnPress));
        EventManager.RegisterClassHandler(typeof(Window), UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler(OnRelease));
    }

    private static void OnPress(object sender, MouseButtonEventArgs eventArgs)
    {
        var window = (Window)sender;
        Point place = window.PointToScreen(eventArgs.GetPosition(window));
        ButtonBase? button = ButtonAt(eventArgs.OriginalSource as DependencyObject);
        isSwallowing = IsSecondPress(button, eventArgs, place);
        if (isSwallowing)
        {
            eventArgs.Handled = true;
            return;
        }

        // A repeat button (a scroll bar's page button) is pressed again and again on purpose, and the thumb moves under the mouse.
        firstButton = button is RepeatButton ? null : button;
        firstTime = eventArgs.Timestamp;
        firstPlace = place;
    }

    private static bool IsSecondPress(ButtonBase? button, MouseButtonEventArgs eventArgs, Point place)
    {
        if (button is not null && GetIsIgnored(button) && eventArgs.ClickCount > 1)
        {
            return true;
        }

        return SecondPress.IsSwallowed(
            firstButton is not null, button == firstButton, TimeSpan.FromMilliseconds(eventArgs.Timestamp - firstTime),
            TimeSpan.FromMilliseconds(GetDoubleClickTime()), place.X - firstPlace.X, place.Y - firstPlace.Y);
    }

    private static void OnRelease(object sender, MouseButtonEventArgs eventArgs)
    {
        if (isSwallowing)
        {
            isSwallowing = false;
            eventArgs.Handled = true;
        }
    }

    private static ButtonBase? ButtonAt(DependencyObject? element)
    {
        while (element is not null and not ButtonBase)
        {
            element = element is Visual or Visual3D ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
        }

        return element as ButtonBase;
    }

    [DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();
}
