using System.Windows;
using System.Windows.Controls;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>
/// The Kit map of a drum track: a list with an editable cell for each name, number, staff line and head. KitMapWindowState holds the logic and shows the change on
/// the staff while the window is open (<paramref name="changed"/> draws the music again); OK closes the window with true, and the Editor keeps the change as one undo step.
/// </summary>
public partial class KitMapWindow : Window
{
    private readonly KitMapWindowState state;
    private readonly Action changed;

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
    }

    /// <summary>A cell was changed: once the edit is in the row, the staff shows the new kit.</summary>
    private void OnCellEditEnding(object sender, DataGridCellEditEndingEventArgs eventArgs)
    {
        if (eventArgs.EditAction == DataGridEditAction.Commit)
        {
            Dispatcher.BeginInvoke(ShowKit);
        }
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

    private void OnOkClick(object sender, RoutedEventArgs eventArgs)
    {
        KitGrid.CommitEdit(DataGridEditingUnit.Row, true);
        string problem = state.Problem;
        ProblemText.Text = problem;
        if (problem.Length == 0)
        {
            DialogResult = true;
        }
    }
}
