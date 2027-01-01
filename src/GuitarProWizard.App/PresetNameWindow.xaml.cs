using System.Windows;
using System.Windows.Controls;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

/// <summary>Asks for the name of a new preset, and lists the saved presets so one can be renamed or deleted.</summary>
public partial class PresetNameWindow : Window
{
    private readonly Func<List<string>> savedNames;
    private readonly Func<string, string> checkName;
    private readonly Func<string, string, string> rename;
    private readonly Func<string, string> delete;
    private readonly Func<string, bool> mayReplace;

    /// <param name="checkName">Checks a new name before Save closes the window; returns "" or the problem.</param>
    /// <param name="rename">Renames a saved preset (old name, new name); returns "" or the problem.</param>
    /// <param name="delete">Deletes a saved preset; returns "" or the problem.</param>
    /// <param name="mayReplace">Asks, while the window is open, whether a saved preset of this name may be replaced; true for a free name.</param>
    public PresetNameWindow(Func<List<string>> savedNames, Func<string, string> checkName, Func<string, string, string> rename, Func<string, string> delete,
        Func<string, bool> mayReplace)
    {
        this.mayReplace = mayReplace;
        this.savedNames = savedNames;
        this.checkName = checkName;
        this.rename = rename;
        this.delete = delete;
        InitializeComponent();
        ShowSavedNames();
        Loaded += (sender, eventArgs) => NameBox.Focus();
        NameBox.TextChanged += (sender, eventArgs) => ShowDefaultButton();
        // Both lines spoke of the name before.
        NameBox.TextChanged += (sender, eventArgs) => ShowProblem("");
        SavedList.SelectionChanged += (sender, eventArgs) => ShowDefaultButton();
    }

    public string PresetName => NameBox.Text.Trim();

    private string? PickedName => SavedList.SelectedItem as string;

    private void ShowSavedNames()
    {
        List<string> names = savedNames();
        SavedList.ItemsSource = names;
        SavedPresetsPanel.Visibility = names.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Enter saves, or renames the picked preset once another name stands in the box.</summary>
    private void ShowDefaultButton()
    {
        bool isRename = PresetNameRules.IsRenameDefault(PickedName, PresetName);
        SaveButton.IsDefault = !isRename;
        RenameButton.IsDefault = isRename;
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

        ShowProblem("");
    }

    /// <summary>Shows why nothing was done (or nothing, for an empty text); only one of the two lines is ever filled.</summary>
    private void ShowProblem(string problem)
    {
        DoneText.Text = "";
        ProblemText.Text = problem;
    }

    private void ShowDone(string sentence)
    {
        ProblemText.Text = "";
        LiveText.SayAgain(DoneText, sentence);
    }

    private void OnSaveClick(object sender, RoutedEventArgs eventArgs)
    {
        // A name that cannot be used keeps the window open with the reason, so nothing has to be typed again.
        string problem = checkName(PresetName);
        ShowProblem(problem);
        if (problem.Length == 0 && mayReplace(PresetName))
        {
            DialogResult = true;
        }
    }

    private void OnRenameClick(object sender, RoutedEventArgs eventArgs)
    {
        if (PickedName is not string oldName)
        {
            return;
        }

        string newName = PresetName;
        string problem = rename(oldName, newName);
        ShowProblem(problem);
        if (problem.Length == 0)
        {
            ShowSavedNames();
            FocusListOrName();
            // Said last: showing the list again empties both lines.
            ShowDone($"Renamed the preset to {newName}.");
        }
    }

    private void OnDeleteClick(object sender, RoutedEventArgs eventArgs)
    {
        if (PickedName is not string name)
        {
            return;
        }

        if (!Dialogs.Ask(DeleteQuestions.SavedPreset(name), "Delete preset", removesFiles: true))
        {
            return;
        }

        string problem = delete(name);
        ShowProblem(problem);
        if (problem.Length == 0)
        {
            NameBox.Text = "";
            ShowSavedNames();
            FocusListOrName();
            ShowDone($"Deleted the preset {name}.");
        }
    }

    /// <summary>The list is made anew, so Rename and Delete are grey: the list takes the keyboard, or the name box when no preset is left.</summary>
    private void FocusListOrName()
    {
        if (SavedList.Items.Count > 0)
        {
            SavedList.Focus();
            return;
        }

        NameBox.Focus();
    }
}
