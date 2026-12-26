using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>What the keyboard is on, for the rule of who owns a key (<see cref="KeyOwnership"/>).</summary>
internal static class FocusedControl
{
    public static bool TakesKeysItself() => KeyOwnership.TakesKeysItself(Place(Keyboard.FocusedElement as DependencyObject));

    /// <summary>The first box, list, pop-up or menu line the element is, or sits in.</summary>
    public static KeyboardPlace Place(DependencyObject? element)
    {
        while (element is not null)
        {
            switch (element)
            {
                case TextBoxBase:
                    return KeyboardPlace.TextBox;
                case ComboBox or ComboBoxItem:
                    return KeyboardPlace.List;
                case Popup:
                    return KeyboardPlace.Popup;
                case MenuItem:
                    return KeyboardPlace.Menu;
            }

            // A pop-up's content has no visual parent that leads to the pop-up, but its logical parent does.
            bool hasVisualParent = element is Visual or System.Windows.Media.Media3D.Visual3D;
            element = LogicalTreeHelper.GetParent(element) ?? (hasVisualParent ? VisualTreeHelper.GetParent(element) : null);
        }

        return KeyboardPlace.Other;
    }
}
