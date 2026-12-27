using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.App;

/// <summary>Makes, changes, renames and deletes the saved scales of "My scales" (<see cref="CustomScaleStore"/>); see MyScalesWindow.xaml.</summary>
public partial class MyScalesWindow : Window
{
    private readonly CustomScaleStore store;
    private readonly List<CheckBox> noteBoxes;

    public MyScalesWindow(CustomScaleStore store)
    {
        this.store = store;
        InitializeComponent();
        noteBoxes = ScaleText.StepChoices.Select((name, step) => new CheckBox
        {
            Content = name,
            IsChecked = step == 0,
            IsEnabled = step != 0,
            Margin = new Thickness(0, 2, 8, 2),
        }).ToList();
        foreach (var box in noteBoxes)
        {
            AutomationProperties.SetName(box, $"Note {box.Content}");
            box.Click += (sender, eventArgs) => ShowProblem("");
        }

        NoteBoxes.ItemsSource = noteBoxes;
        ShowSaved(null);
        Loaded += (sender, eventArgs) => NameBox.Focus();
    }

    private int TickedMask => CustomScaleStore.MaskOf(noteBoxes.Select((box, step) => (box, step)).Where(pair => pair.box.IsChecked == true).Select(pair => pair.step));

    private string? PickedName => SavedList.SelectedItem as string;

    private void ShowSaved(string? pick)
    {
        SavedList.ItemsSource = store.Names;
        EmptyHint.Visibility = store.Names.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SavedList.SelectedItem = pick;
    }

    private void OnSavedScaleSelected(object sender, SelectionChangedEventArgs eventArgs)
    {
        if (PickedName is not string name || store.Find(name) is not Scale scale)
        {
            return;
        }

        NameBox.Text = name;
        for (int step = 1; step < noteBoxes.Count; step++)
        {
            noteBoxes[step].IsChecked = scale.Intervals.Contains(step);
        }

        ShowProblem("");
    }

    private void OnNameChanged(object sender, TextChangedEventArgs eventArgs) => ShowProblem("");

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

    private void TickNotes(int mask)
    {
        for (int step = 1; step < noteBoxes.Count; step++)
        {
            noteBoxes[step].IsChecked = (mask & (1 << step)) != 0;
        }
    }

    private void OnSaveClick(object sender, RoutedEventArgs eventArgs)
    {
        // Looked at first: nothing is asked about a scale that cannot be saved.
        string problem = CustomScaleStore.ProblemOfSave(NameBox.Text, TickedMask);
        if (problem.Length > 0)
        {
            ShowProblem(problem);
            return;
        }

        // Saving over a name that exists asks first, as deleting does (one rule for every saved item).
        bool replaces = store.Find(NameBox.Text) is not null;
        if (replaces && !Dialogs.Ask($"Replace the scale {NameBox.Text.Trim()}?\n\nA saved scale with this name already exists.", "Replace"))
        {
            return;
        }

        string name = NameBox.Text.Trim();
        string result = store.Save(NameBox.Text, TickedMask);
        Report(result, name);
        if (result.Length == 0)
        {
            ShowDone($"Saved the scale {name}.");
        }
    }

    private void OnRenameClick(object sender, RoutedEventArgs eventArgs)
    {
        string result = PickedName is string name ? store.Rename(name, NameBox.Text) : "Pick the scale to rename in the list first.";
        string newName = NameBox.Text.Trim();
        // Showing the list again ticks the saved notes, so the ticks the musician changed are remembered first.
        int ticked = TickedMask;
        Report(result, newName);
        if (result.Length > 0)
        {
            return;
        }

        string unsaved = store.UnsavedNotesSentence(newName, ticked);
        if (unsaved.Length > 0)
        {
            TickNotes(ticked);
        }

        ShowDone(unsaved.Length > 0 ? unsaved : $"Renamed the scale to {newName}.");
    }

    private void OnDeleteClick(object sender, RoutedEventArgs eventArgs)
    {
        if (PickedName is not string name)
        {
            ShowProblem("Pick the scale to delete in the list first.");
            return;
        }

        if (!Dialogs.Ask($"Delete the scale {name}?\n\nThis cannot be undone.", "Delete", removesFiles: true))
        {
            return;
        }

        string result = store.Delete(name);
        Report(result, null);
        if (result.Length == 0)
        {
            ShowDone($"Deleted the scale {name}.");
        }
    }

    /// <summary>Shows the sentence of a refusal, or the list again after a change (with the changed scale picked).</summary>
    private void Report(string problem, string? pick)
    {
        ShowProblem(problem);
        if (problem.Length == 0)
        {
            ShowSaved(pick);
        }
    }
}
