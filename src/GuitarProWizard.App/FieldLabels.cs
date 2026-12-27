using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace GuitarProWizard.App;

/// <summary>
/// For a row made of a label and its field (the Field style in App.xaml): the box or drop-down next to the label is named
/// by it, so a screen reader says "Bars per part, edit" and not just "edit". The first child text is the label. A tooltip of the row
/// explains the field, so it becomes the field's help text.
/// </summary>
public static class FieldLabels
{
    public static readonly DependencyProperty NamesItsFieldsProperty = DependencyProperty.RegisterAttached(
        "NamesItsFields", typeof(bool), typeof(FieldLabels), new PropertyMetadata(false, OnNamesItsFieldsChanged));

    public static bool GetNamesItsFields(DependencyObject row) => (bool)row.GetValue(NamesItsFieldsProperty);

    public static void SetNamesItsFields(DependencyObject row, bool value) => row.SetValue(NamesItsFieldsProperty, value);

    private static void OnNamesItsFieldsChanged(DependencyObject sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (sender is DockPanel row && (bool)eventArgs.NewValue)
        {
            row.Loaded += (_, _) => NameFields(row);
        }
    }

    private static void NameFields(DockPanel row)
    {
        // A row that starts with a button (a folder box and its Browse button) has no label text; the box is named in the window.
        if (row.Children.Count == 0 || row.Children[0] is not TextBlock label)
        {
            return;
        }

        foreach (UIElement child in row.Children)
        {
            bool isField = child is TextBox or ComboBox or Slider;
            if (isField && AutomationProperties.GetLabeledBy(child) == null && AutomationProperties.GetName(child).Length == 0)
            {
                AutomationProperties.SetLabeledBy(child, label);
            }

            if (isField && row.ToolTip is string explanation && AutomationProperties.GetHelpText(child).Length == 0)
            {
                AutomationProperties.SetHelpText(child, explanation);
            }
        }
    }
}
