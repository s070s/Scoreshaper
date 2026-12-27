using System.Windows;
using System.Windows.Controls;

namespace GuitarProWizard.App;

/// <summary>
/// A list that can be typed in, for a name that may be new: what is typed stays as typed. WPF would otherwise complete "Blues" to the entry "Blues rock"
/// and add the letters to the text that is read. Every such list is made here (R15-S02-001).
/// </summary>
internal static class TypedList
{
    public static readonly DependencyProperty KeepsTypedTextProperty = DependencyProperty.RegisterAttached(
        "KeepsTypedText", typeof(bool), typeof(TypedList), new PropertyMetadata(false, OnKeepsTypedTextChanged));

    public static bool GetKeepsTypedText(ComboBox box) => (bool)box.GetValue(KeepsTypedTextProperty);

    public static void SetKeepsTypedText(ComboBox box, bool value) => box.SetValue(KeepsTypedTextProperty, value);

    private static void OnKeepsTypedTextChanged(DependencyObject target, DependencyPropertyChangedEventArgs change)
    {
        if (target is ComboBox box && change.NewValue is true)
        {
            Apply(box);
        }
    }

    public static void Apply(ComboBox box)
    {
        box.IsEditable = true;
        box.IsTextSearchEnabled = false;
        box.DropDownOpened += (_, _) => ForgetOtherChoice(box);
    }

    /// <summary>
    /// Without completion the chosen entry no longer follows the typed text. An entry that is chosen still would not be taken when it is picked again,
    /// so the choice goes when the text says something else.
    /// </summary>
    private static void ForgetOtherChoice(ComboBox box)
    {
        if (box.SelectedItem is not { } chosen || box.Text == chosen.ToString())
        {
            return;
        }

        string typed = box.Text;
        box.SelectedIndex = -1;
        box.Text = typed;
    }
}
