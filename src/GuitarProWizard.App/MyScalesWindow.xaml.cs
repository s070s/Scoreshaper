using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.App;

/// <summary>Makes, changes, renames and deletes the saved scales of "My scales" (<see cref="CustomScaleStore"/>); see MyScalesWindow.xaml.</summary>
public partial class MyScalesWindow : Window
{
    /// <summary>The step names of the 12 notes above the root, as musicians write them.</summary>
    private static readonly string[] StepNames = ["Root", "b2", "2", "b3", "3", "4", "#4 / b5", "5", "b6", "6", "b7", "7"];

    private readonly CustomScaleStore store;
    private readonly List<CheckBox> noteBoxes;

    public MyScalesWindow(CustomScaleStore store)
    {
        this.store = store;
        InitializeComponent();
        noteBoxes = StepNames.Select((name, step) => new CheckBox
        {
            Content = name,
            IsChecked = step == 0,
            IsEnabled = step != 0,
            Margin = new Thickness(0, 2, 8, 2),
        }).ToList();
        foreach (var box in noteBoxes)
        {
            AutomationProperties.SetName(box, $"Note {box.Content}");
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

        ProblemText.Text = "";
    }

    private void OnSaveClick(object sender, RoutedEventArgs eventArgs)
    {
        // Saving over a name that exists asks first, as deleting does (one rule for every saved item).
        bool replaces = store.Find(NameBox.Text) is not null;
        if (replaces && !Dialogs.Ask($"Replace the scale {NameBox.Text.Trim()}?\n\nA saved scale with this name already exists.", "Replace"))
        {
            return;
        }

        Report(store.Save(NameBox.Text, TickedMask), NameBox.Text.Trim());
    }

    private void OnRenameClick(object sender, RoutedEventArgs eventArgs)
    {
        string result = PickedName is string name ? store.Rename(name, NameBox.Text) : "Pick the scale to rename in the list first.";
        Report(result, NameBox.Text.Trim());
    }

    private void OnDeleteClick(object sender, RoutedEventArgs eventArgs)
    {
        if (PickedName is not string name)
        {
            Report("Pick the scale to delete in the list first.", null);
            return;
        }

        if (Dialogs.Ask($"Delete the scale {name}?\n\nThis cannot be undone.", "Delete", removesFiles: true))
        {
            Report(store.Delete(name), null);
        }
    }

    /// <summary>Shows the sentence of a refusal, or the list again after a change (with the changed scale picked).</summary>
    private void Report(string problem, string? pick)
    {
        ProblemText.Text = problem;
        if (problem.Length == 0)
        {
            ShowSaved(pick);
        }
    }
}
