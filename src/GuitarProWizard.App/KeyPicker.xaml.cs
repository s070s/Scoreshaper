using System.Windows;
using System.Windows.Controls;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.App;

/// <summary>
/// Picks a key as a root note and Major or Minor; see KeyPicker.xaml. <see cref="KeyText"/> is the pick as text ("A Minor"); an
/// older stored key ("C/Am") is shown as its major key, and a text that names no key leaves both boxes empty until a pick is made.
/// </summary>
public partial class KeyPicker : UserControl
{
    public static readonly DependencyProperty KeyTextProperty = DependencyProperty.Register(
        nameof(KeyText), typeof(string), typeof(KeyPicker),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (picker, _) => ((KeyPicker)picker).ShowKeyText()));

    /// <summary>True while the boxes are set from <see cref="KeyText"/>, so their change does not write it back.</summary>
    private bool isShowing;

    public KeyPicker()
    {
        InitializeComponent();
        RootBox.ItemsSource = KeyPick.Roots;
        QualityBox.ItemsSource = KeyPick.Qualities;
        ShowKeyText();
    }

    public string KeyText
    {
        get => (string)GetValue(KeyTextProperty);
        set => SetValue(KeyTextProperty, value);
    }

    /// <summary>The key the boxes show now; an empty box counts as C or Major.</summary>
    public KeyPick Pick => new((string?)RootBox.SelectedItem ?? KeyPick.CMajor.Root, (KeyQuality?)QualityBox.SelectedItem ?? KeyQuality.Major);

    private void ShowKeyText()
    {
        isShowing = true;
        if (KeyPick.Parse(KeyText) is not KeyPick pick)
        {
            RootBox.SelectedItem = null;
            QualityBox.SelectedItem = null;
            isShowing = false;
            return;
        }

        // A root the list leaves out (Cb Major, 7 flats) shows its usual spelling (B Major).
        RootBox.SelectedItem = KeyPick.Roots.Contains(pick.Root) ? pick.Root : KeyNames.MajorName(KeyNames.UsualKey(pick.Key.Class).Signature);
        QualityBox.SelectedItem = pick.Quality;
        isShowing = false;
    }

    private void OnPartChanged(object sender, SelectionChangedEventArgs eventArgs)
    {
        if (isShowing)
        {
            return;
        }

        KeyText = Pick.Text;
    }
}
