using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using GuitarProWizard.App.ViewModels;

namespace GuitarProWizard.App;

/// <summary>
/// For a number box: text that is not a whole number (abc, 4.5, empty) never reaches the setting, which keeps its last
/// good value. The box tells the window's view model, which shows "Please type a whole number from 1 to 999." and
/// locks Preview and Process until the text is fixed. Use it as app:NumberBoxCheck.Field="Split.BarsPerPart" (the
/// setting's field name, the same as in Errors[...] under the box).
/// </summary>
public static class NumberBoxCheck
{
    /// <summary>The field name of the Copies box of a track change: its problem is shown on its own row.</summary>
    public const string OperationCopiesField = "Operations.Copies";

    public static readonly DependencyProperty FieldProperty = DependencyProperty.RegisterAttached(
        "Field", typeof(string), typeof(NumberBoxCheck), new PropertyMetadata("", OnFieldChanged));

    public static string GetField(DependencyObject box) => (string)box.GetValue(FieldProperty);

    public static void SetField(DependencyObject box, string field) => box.SetValue(FieldProperty, field);

    private static void OnFieldChanged(DependencyObject sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (sender is not TextBox box)
        {
            return;
        }

        MainViewModel? viewModel = null;
        void Report(bool boxIsGone = false)
        {
            // A box that is hidden (another split method), disabled or gone (another tab) is not used, so it cannot
            // block a run. Its unreadable text is put back to the setting's last good value, which the run uses.
            bool isUsed = !boxIsGone && box.IsVisible && box.IsEnabled;
            if (!isUsed && !IsWholeNumber(box.Text))
            {
                box.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
            }

            bool isReadable = !isUsed || IsWholeNumber(box.Text);
            string field = GetField(box);
            if (field == OperationCopiesField)
            {
                // The Copies box of a track change belongs to its row, which shows the message.
                if (box.DataContext is TrackOperationViewModel row)
                {
                    row.CopiesAreUnreadable = !isReadable;
                }

                return;
            }

            viewModel?.SetNumberReadable(field, isReadable);
        }

        box.Loaded += (_, _) =>
        {
            viewModel = Window.GetWindow(box)?.DataContext as MainViewModel;
            Report();
        };
        box.Unloaded += (_, _) => Report(boxIsGone: true);
        box.TextChanged += (_, _) => Report();
        box.IsVisibleChanged += (_, _) => Report();
        box.IsEnabledChanged += (_, _) => Report();
    }

    /// <summary>Spaces and a minus sign are fine ("-3", " 8 "); the setting itself checks the range.</summary>
    private static bool IsWholeNumber(string text) => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out _);
}
