using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.App;

/// <summary>Makes, changes, renames and deletes the saved scales of "My scales" (<see cref="CustomScaleStore"/>); see MyScalesWindow.xaml.</summary>
public partial class MyScalesWindow : Window
{
    private readonly CustomScaleStore store;
    private readonly List<CheckBox> noteBoxes;
    private readonly int root;
    private readonly ScaleHearing hearing;
    private bool isFollowing;

    /// <param name="root">The root the scale is heard on, from 0 (C) to 11 (B).</param>
    public MyScalesWindow(CustomScaleStore store, int root = 0)
    {
        this.store = store;
        this.root = root;
        var player = new SongPlayer { LogsPlays = false };
        hearing = new ScaleHearing(midi => player.Play(midi, TimeSpan.Zero), player.Stop);
        player.Finished += reason =>
        {
            hearing.Ended(reason);
            player.Stop();
            ShowHearing();
        };
        Closed += (sender, eventArgs) => player.Dispose();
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
            Ticks.WhenTicked(box, OnNotesTicked);
        }

        NoteBoxes.ItemsSource = noteBoxes;
        ShowSaved(null);
        CopyList.SelectedIndex = 0;
        ShowSteps();
        Loaded += (sender, eventArgs) => NameBox.Focus();
    }

    /// <summary>The scale saved, or renamed, last while the window was open; null when none was.</summary>
    public string? SavedScale { get; private set; }

    /// <summary>Shows the window and returns the scale saved there, null when none was saved or the program has no My scales.</summary>
    public static string? Open(Window? owner, int root = 0)
    {
        if (ScaleCatalog.CustomScales is not { } store)
        {
            return null;
        }

        var window = new MyScalesWindow(store, root) { Owner = owner };
        window.ShowDialog();
        return window.SavedScale is { } saved ? store.Find(saved)?.Name : null;
    }

    private int TickedMask => CustomScaleStore.MaskOf(noteBoxes.Select((box, step) => (box, step)).Where(pair => pair.box.IsChecked == true).Select(pair => pair.step));

    private string? PickedName => SavedList.SelectedItem as string;

    private void ShowSaved(string? pick)
    {
        SavedList.ItemsSource = store.Names;
        string? toCopy = CopyList.SelectedItem as string;
        CopyList.ItemsSource = ScaleCatalog.Names.ToList();
        CopyList.SelectedItem = toCopy;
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
        TickNotes(scale.Mask);
        ShowSteps();
        ShowProblem("");
    }

    private void OnNotesTicked()
    {
        if (!isFollowing)
        {
            ShowSteps();
            ShowProblem("");
        }
    }

    /// <summary>The steps of the ticked notes.</summary>
    private void ShowSteps()
    {
        isFollowing = true;
        StepsBox.Text = ScaleSteps.Format(new Scale("", TickedMask));
        isFollowing = false;
    }

    /// <summary>Typed steps tick their notes; while they do not add up, the line says what is wrong and the notes stay.</summary>
    private void OnStepsChanged(object sender, TextChangedEventArgs eventArgs)
    {
        if (isFollowing)
        {
            return;
        }

        var (mask, problem) = ScaleSteps.Parse(StepsBox.Text);
        ShowProblem(problem);
        if (problem.Length == 0)
        {
            TickNotes(mask);
        }
    }

    private void OnCopyClick(object sender, RoutedEventArgs eventArgs)
    {
        if (CopyList.SelectedItem is not string name || ScaleCatalog.Find(name) is not { } scale)
        {
            ShowProblem("Pick the scale to copy in the list first.");
            return;
        }

        SavedList.SelectedItem = null;
        NameBox.Text = store.CopyNameOf(name);
        TickNotes(scale.Mask);
        ShowSteps();
        ShowDone($"The notes of {name} are filled in. Change them, then press Save.");
        NameBox.Focus();
    }

    private void OnHearClick(object sender, RoutedEventArgs eventArgs)
    {
        // Typed steps that are wrong are explained already; the ticked notes would be another scale.
        string problem = ScaleSteps.Parse(StepsBox.Text).Problem;
        if (problem.Length > 0 && !hearing.IsPlaying)
        {
            ShowProblem(problem);
            return;
        }

        hearing.Press(new ScaleChoice(new Scale("", TickedMask), root));
        ShowHearing();
    }

    private void ShowHearing()
    {
        HearButton.Content = hearing.ButtonText;
        ShowProblem(hearing.Line);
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
        bool wasFollowing = isFollowing;
        isFollowing = true;
        for (int step = 1; step < noteBoxes.Count; step++)
        {
            noteBoxes[step].IsChecked = (mask & (1 << step)) != 0;
        }

        isFollowing = wasFollowing;
    }

    private void OnSaveClick(object sender, RoutedEventArgs eventArgs)
    {
        // Looked at first: nothing is asked about a scale that cannot be saved.
        string stepsProblem = ScaleSteps.Parse(StepsBox.Text).Problem;
        string problem = stepsProblem.Length > 0 ? stepsProblem : CustomScaleStore.ProblemOfSave(NameBox.Text, TickedMask);
        if (problem.Length > 0)
        {
            ShowProblem(problem);
            return;
        }

        // Saving over a name that exists asks first, as deleting does (one rule for every saved item).
        bool replaces = store.Find(NameBox.Text) is not null;
        if (replaces && !Dialogs.Ask($"Replace the scale {NameBox.Text.Trim()}?\n\n{DeleteQuestions.SavedAlready("scale")}", "Replace"))
        {
            return;
        }

        string name = NameBox.Text.Trim();
        string result = store.Save(NameBox.Text, TickedMask);
        Report(result, name);
        if (result.Length == 0)
        {
            SavedScale = name;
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

        SavedScale = newName;
        string unsaved = store.UnsavedNotesSentence(newName, ticked);
        if (unsaved.Length > 0)
        {
            TickNotes(ticked);
            ShowSteps();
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
