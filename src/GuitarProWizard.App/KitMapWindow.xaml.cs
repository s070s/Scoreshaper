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

    /// <summary>Enter in the name box saves the kit, like its button; OK stays the default for the rest of the window.</summary>
    private void OnSaveNameKeyDown(object sender, System.Windows.Input.KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == System.Windows.Input.Key.Enter)
        {
            eventArgs.Handled = true;
            OnSaveClick(sender, eventArgs);
        }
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
        ProblemText.Text = KitMapWindowState.NumberNeeded(column);
        return false;
    }

    private void ShowKit()
    {
        ProblemText.Text = state.Show();
        changed();
    }

    private void OnAddClick(object sender, RoutedEventArgs eventArgs)
    {
        var result = state.Add(KitMap.GeneralMidi[Math.Max(0, AddBox.SelectedIndex)].Sound);
        ProblemText.Text = result.Success ? "" : result.Message;
        if (result.Success)
        {
            ShowKit();
            KitGrid.ScrollIntoView(state.Rows[^1]);
        }
    }

    private void OnDeleteClick(object sender, RoutedEventArgs eventArgs)
    {
        if (KitGrid.SelectedItem is not KitRow row)
        {
            ProblemText.Text = "Pick a drum in the list first.";
            return;
        }

        var result = state.Delete(row);
        ProblemText.Text = result.Success ? "" : result.Message;
        if (result.Success)
        {
            ShowKit();
        }
    }

    private void OnStandardClick(object sender, RoutedEventArgs eventArgs)
    {
        state.UseStandardKit();
        ShowKit();
    }

    /// <summary>Keeps the rows under the typed name; an existing name asks the Replace question first.</summary>
    private void OnSaveClick(object sender, RoutedEventArgs eventArgs)
    {
        if (!CommitTable())
        {
            return;
        }

        string name = SaveNameBox.Text.Trim();
        if (KitMapWindowState.IsSaved(name) && !Dialogs.Ask($"Replace the kit {name}?\n\nA saved kit with this name already exists.", "Replace"))
        {
            return;
        }

        var result = state.SaveAs(name);
        ProblemText.Text = result.Success ? "" : result.Message;
        SavedBox.ItemsSource = KitMapWindowState.SavedKits;
    }

    private void OnLoadClick(object sender, RoutedEventArgs eventArgs)
    {
        if (SavedBox.SelectedItem is not string name)
        {
            ProblemText.Text = "Pick a saved kit in the list first.";
            return;
        }

        var result = state.Load(name);
        ProblemText.Text = result.Message;
        if (result.Success)
        {
            string problem = state.Show();
            ProblemText.Text = problem.Length > 0 ? problem : result.Message;
            changed();
        }
    }

    private void OnDeleteKitClick(object sender, RoutedEventArgs eventArgs)
    {
        if (SavedBox.SelectedItem is not string name)
        {
            ProblemText.Text = "Pick a saved kit in the list first.";
            return;
        }

        if (!Dialogs.Ask($"Delete the kit {name}?\n\nThis cannot be undone.", "Delete", removesFiles: true))
        {
            return;
        }

        var result = KitMapWindowState.DeleteSaved(name);
        ProblemText.Text = result.Success ? "" : result.Message;
        SavedBox.ItemsSource = KitMapWindowState.SavedKits;
    }

    private void OnOkClick(object sender, RoutedEventArgs eventArgs)
    {
        if (!CommitTable())
        {
            return;
        }

        string problem = state.Problem;
        ProblemText.Text = problem;
        if (problem.Length == 0)
        {
            DialogResult = true;
        }
    }
}
