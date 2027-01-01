using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>
/// The Kit map of a drum track: a list with an editable cell for each name, number, staff line and head. KitMapWindowState holds the logic and shows the change on
/// the staff while the window is open (<paramref name="changed"/> draws the music again); OK closes the window with true, and the Editor keeps the change as one undo step.
/// </summary>
public partial class KitMapWindow : Window
{
    private static readonly Core.Settings.WindowPlacementStore placeStore = new(fileName: "kit-map-window.json");

    private readonly KitMapWindowState state;
    private readonly Action changed;
    private DispatcherOperation? waitingShow;

    public KitMapWindow(KitMapWindowState state, Action changed)
    {
        this.state = state;
        this.changed = changed;
        InitializeComponent();
        TrackText.Text = state.TrackName;
        HeadColumn.ItemsSource = KitMap.HeadWords;
        KitGrid.ItemsSource = state.Rows;
        AddBox.ItemsSource = KitMap.GeneralMidi.Select(piece => $"{piece.Name} ({piece.Sound})").ToList();
        AddBox.SelectedIndex = 0;
        SavedBox.ItemsSource = KitMapWindowState.SavedKits;
        EnterInNameBox.Runs(SaveNameBox, () => OnSaveClick(this, new RoutedEventArgs()));
        Loaded += (sender, eventArgs) => FirstFocus.Row(KitGrid);
    }

    /// <summary>The window opens where it was closed last time (see WindowPlacementKeeper).</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowPlacementKeeper.RestoreDialog(this, placeStore, restoreSize: true);
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        WindowPlacementKeeper.Save(this, placeStore);
    }

    /// <summary>A cell was changed: once the edit is in the row, the staff shows the new kit.</summary>
    private void OnCellEditEnding(object sender, DataGridCellEditEndingEventArgs eventArgs)
    {
        if (eventArgs.EditAction == DataGridEditAction.Commit)
        {
            waitingShow = Dispatcher.BeginInvoke(ShowKit);
        }
    }

    /// <summary>Writes the cell being edited into its row. False when its text is no number: the window says which number is needed.</summary>
    private bool CommitTable()
    {
        string column = KitGrid.CurrentColumn?.Header as string ?? "";
        if (KitGrid.CommitEdit(DataGridEditingUnit.Row, true))
        {
            return true;
        }

        // CellEditEnding came before the text was checked: the drawing it asked for would empty the sentence at once.
        waitingShow?.Abort();
        ShowProblem(KitMapWindowState.NumberNeeded(column));
        return false;
    }

    private void ShowKit()
    {
        ShowProblem(state.Show());
        changed();
    }

    /// <summary>Shows why nothing was done (or nothing, for an empty text); only one of the two lines is ever filled.</summary>
    private void ShowProblem(string problem)
    {
        DoneText.Text = "";
        ProblemText.Text = problem;
    }

    /// <summary>Says what was done, unless the rows hold a fault: then its sentence stays.</summary>
    private void ShowDone(string sentence)
    {
        if (state.Problem.Length == 0)
        {
            ProblemText.Text = "";
            LiveText.SayAgain(DoneText, sentence);
        }
    }

    /// <summary>Another drum or saved kit is picked: a red line about the choice before goes, one about a fault in the rows stays.</summary>
    private void OnPicked(object sender, SelectionChangedEventArgs eventArgs) => ShowProblem(state.Problem);

    private void OnSaveNameChanged(object sender, TextChangedEventArgs eventArgs) => DoneText.Text = "";

    private void OnAddClick(object sender, RoutedEventArgs eventArgs)
    {
        var result = state.Add(KitMap.GeneralMidi[Math.Max(0, AddBox.SelectedIndex)].Sound);
        ShowProblem(result.Success ? "" : result.Message);
        if (result.Success)
        {
            ShowKit();
            KitGrid.ScrollIntoView(state.Rows[^1]);
            ShowDone($"Added the drum {state.Rows[^1].Name}.");
        }
    }

    private void OnDeleteClick(object sender, RoutedEventArgs eventArgs)
    {
        if (KitGrid.SelectedItem is not KitRow row)
        {
            ShowProblem("Pick a drum in the list first.");
            return;
        }

        string drum = row.Name;
        var result = state.Delete(row);
        ShowProblem(result.Success ? "" : result.Message);
        if (result.Success)
        {
            ShowKit();
            ShowDone($"Deleted the drum {drum}.");
        }
    }

    private void OnStandardClick(object sender, RoutedEventArgs eventArgs)
    {
        state.UseStandardKit();
        ShowKit();
        ShowDone("Set the standard kit.");
    }

    /// <summary>Keeps the rows under the typed name; an existing name asks the Replace question first.</summary>
    private void OnSaveClick(object sender, RoutedEventArgs eventArgs)
    {
        if (!CommitTable())
        {
            return;
        }

        string name = SaveNameBox.Text.Trim();
        // Looked at first: nothing is asked about a kit that cannot be saved.
        string problem = state.ProblemOfSaveAs(name);
        if (problem.Length > 0)
        {
            ShowProblem(problem);
            return;
        }

        if (KitMapWindowState.IsSaved(name) && !Dialogs.Ask($"Replace the kit {name}?\n\n{DeleteQuestions.SavedAlready("kit")}", "Replace"))
        {
            return;
        }

        object? chosenBefore = SavedBox.SelectedItem;
        var result = state.SaveAs(name);
        // The list first: filling it again empties the lines.
        SavedBox.ItemsSource = KitMapWindowState.SavedKits;
        SavedBox.SelectedItem = result.Success ? name : chosenBefore;
        ShowProblem(result.Success ? "" : result.Message);
        if (result.Success)
        {
            ShowDone($"Saved the kit {name}.");
        }
    }

    private void OnLoadClick(object sender, RoutedEventArgs eventArgs)
    {
        if (SavedBox.SelectedItem is not string name)
        {
            ShowProblem("Pick a saved kit in the list first.");
            return;
        }

        var result = state.Load(name);
        if (!result.Success)
        {
            ShowProblem(result.Message);
            return;
        }

        ShowKit();
        if (result.Message.Length > 0)
        {
            ShowDone(result.Message);
        }
    }

    private void OnDeleteKitClick(object sender, RoutedEventArgs eventArgs)
    {
        if (SavedBox.SelectedItem is not string name)
        {
            ShowProblem("Pick a saved kit in the list first.");
            return;
        }

        if (!Dialogs.Ask($"Delete the kit {name}?\n\nThis cannot be undone.", "Delete", removesFiles: true))
        {
            return;
        }

        var result = KitMapWindowState.DeleteSaved(name);
        SavedBox.ItemsSource = KitMapWindowState.SavedKits;
        ShowProblem(result.Success ? "" : result.Message);
        if (result.Success)
        {
            ShowDone($"Deleted the kit {name}.");
        }
    }

    private void OnOkClick(object sender, RoutedEventArgs eventArgs)
    {
        if (!CommitTable())
        {
            return;
        }

        string problem = state.Problem;
        ShowProblem(problem);
        if (problem.Length == 0)
        {
            DialogResult = true;
        }
    }
}
