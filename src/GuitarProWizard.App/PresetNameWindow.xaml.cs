using System.Windows;
using System.Windows.Controls;

namespace GuitarProWizard.App;

/// <summary>Asks for the name of a new preset, and lists the saved presets so one can be renamed or deleted.</summary>
public partial class PresetNameWindow : Window
{
    private readonly Func<List<string>> savedNames;
    private readonly Func<string, string, string> rename;
    private readonly Func<string, string> delete;

    /// <param name="rename">Renames a saved preset (old name, new name); returns "" or the problem.</param>
    /// <param name="delete">Deletes a saved preset; returns "" or the problem.</param>
    public PresetNameWindow(Func<List<string>> savedNames, Func<string, string, string> rename, Func<string, string> delete)
    {
        this.savedNames = savedNames;
        this.rename = rename;
        this.delete = delete;
        InitializeComponent();
        ShowSavedNames();
        Loaded += (sender, eventArgs) => NameBox.Focus();
    }

    public string PresetName => NameBox.Text.Trim();

    private string? PickedName => SavedList.SelectedItem as string;

    private void ShowSavedNames()
    {
        List<string> names = savedNames();
        SavedList.ItemsSource = names;
        SavedPresetsPanel.Visibility = names.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSavedPresetSelected(object sender, SelectionChangedEventArgs eventArgs)
    {
        bool isPicked = PickedName is not null;
        RenameButton.IsEnabled = isPicked;
        DeleteButton.IsEnabled = isPicked;
        if (isPicked)
        {
            NameBox.Text = PickedName;
        }

        ProblemText.Text = "";
    }

    private void OnSaveClick(object sender, RoutedEventArgs eventArgs)
    {
        DialogResult = true;
    }

    private void OnRenameClick(object sender, RoutedEventArgs eventArgs)
    {
        if (PickedName is not string oldName)
        {
            return;
        }

        string problem = rename(oldName, PresetName);
        ProblemText.Text = problem;
        if (problem.Length == 0)
        {
            ShowSavedNames();
        }
    }

    private void OnDeleteClick(object sender, RoutedEventArgs eventArgs)
    {
        if (PickedName is not string name)
        {
            return;
        }

        var answer = MessageBox.Show(this, $"Delete the saved preset \"{name}\"?", Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        string problem = delete(name);
        ProblemText.Text = problem;
        if (problem.Length == 0)
        {
            NameBox.Text = "";
            ShowSavedNames();
        }
    }
}
