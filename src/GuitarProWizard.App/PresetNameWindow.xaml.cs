using System.Windows;

namespace GuitarProWizard.App;

/// <summary>Asks for the name of a new preset.</summary>
public partial class PresetNameWindow : Window
{
    public PresetNameWindow()
    {
        InitializeComponent();
        Loaded += (sender, eventArgs) => NameBox.Focus();
    }

    public string PresetName => NameBox.Text.Trim();

    private void OnSaveClick(object sender, RoutedEventArgs eventArgs)
    {
        DialogResult = true;
    }
}
