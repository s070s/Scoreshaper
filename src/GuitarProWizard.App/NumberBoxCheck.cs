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
            // A box that is hidden (another split method) or gone (another tab) is not used, so it cannot block a run.
            bool isReadable = boxIsGone || !box.IsVisible || IsWholeNumber(box.Text);
            viewModel?.SetNumberReadable(GetField(box), isReadable);
        }

        box.Loaded += (_, _) =>
        {
            viewModel = Window.GetWindow(box)?.DataContext as MainViewModel;
            Report();
        };
        box.Unloaded += (_, _) => Report(boxIsGone: true);
        box.TextChanged += (_, _) => Report();
        box.IsVisibleChanged += (_, _) => Report();
    }

    /// <summary>Spaces and a minus sign are fine ("-3", " 8 "); the setting itself checks the range.</summary>
    private static bool IsWholeNumber(string text) => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out _);
}
