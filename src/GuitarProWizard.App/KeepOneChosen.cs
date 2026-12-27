using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace GuitarProWizard.App;

/// <summary>
/// For a list used as a row of radio buttons (app:KeepOneChosen.IsOn="True"): Ctrl+click or Ctrl+Space on the chosen line leaves a
/// list box with nothing chosen, so the line that was chosen is chosen again.
/// </summary>
public static class KeepOneChosen
{
    public static readonly DependencyProperty IsOnProperty =
        DependencyProperty.RegisterAttached("IsOn", typeof(bool), typeof(KeepOneChosen), new PropertyMetadata(false, OnIsOnChanged));

    public static bool GetIsOn(DependencyObject list) => (bool)list.GetValue(IsOnProperty);

    public static void SetIsOn(DependencyObject list, bool value) => list.SetValue(IsOnProperty, value);

    private static void OnIsOnChanged(DependencyObject element, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (element is not ListBox list)
        {
            return;
        }

        list.SelectionChanged -= PutBack;
        if (eventArgs.NewValue is true)
        {
            list.SelectionChanged += PutBack;
        }
    }

    private static void PutBack(object sender, SelectionChangedEventArgs eventArgs)
    {
        var list = (ListBox)sender;
        // Only a press takes the choice away this way: a view model that shows "nothing" (an unknown time signature) is left alone.
        bool isPressed = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && (list.IsMouseOver || list.IsKeyboardFocusWithin);
        if (isPressed && list.SelectedIndex < 0 && eventArgs.RemovedItems.Count > 0)
        {
            list.SelectedItem = eventArgs.RemovedItems[0];
        }
    }
}
