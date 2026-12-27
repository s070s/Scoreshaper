using System.Windows;
using System.Windows.Controls;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>
/// The Tempo changes window (Tools menu): the first bar and every tempo mark, and Change and Remove for a picked mark at the start of a bar. TempoChangesWindowState
/// does the work through the Tempo command; each change is one undo step, shows in the music at once (<paramref name="changed"/> draws it again) and there is nothing to cancel.
/// </summary>
public partial class TempoChangesWindow : Window
{
    private readonly TempoChangesWindowState state;
    private readonly Action changed;

    public TempoChangesWindow(TempoChangesWindowState state, Action changed)
    {
        this.state = state;
        this.changed = changed;
        InitializeComponent();
        ShowRows(null);
        Loaded += (sender, eventArgs) => TempoBox.Focus();
    }

    private void ShowRows(int? pickedBar)
    {
        TempoGrid.ItemsSource = state.Rows;
        HeadingText.Text = state.Heading;
        var picked = state.Rows.FirstOrDefault(row => row.Bar == pickedBar) ?? (state.Rows.Count > 0 ? state.Rows[0] : null);
        TempoGrid.SelectedItem = picked;
        if (picked is not null)
        {
            TempoGrid.ScrollIntoView(picked);
        }
    }

    private void OnRowPicked(object sender, SelectionChangedEventArgs eventArgs)
    {
        if (TempoGrid.SelectedItem is TempoChangeRow row)
        {
            TempoBox.Text = row.TempoText;
            TempoBox.SelectAll();
            ChangeButton.IsEnabled = row.CanChange;
            RemoveButton.IsEnabled = row.CanChange;
        }
    }

    private void OnTempoKeyDown(object sender, System.Windows.Input.KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == System.Windows.Input.Key.Enter)
        {
            eventArgs.Handled = true;
            OnChangeClick(sender, eventArgs);
        }
    }

    private void OnChangeClick(object sender, RoutedEventArgs eventArgs) => Run(row => state.Edit(row.Bar, TempoBox.Text));

    private void OnRemoveClick(object sender, RoutedEventArgs eventArgs) => Run(row => state.Remove(row.Bar));

    /// <summary>Runs the change on the picked row and, when it worked, shows the new rows and draws the music again; else says why not.</summary>
    private void Run(Func<TempoChangeRow, EditResult> change)
    {
        if (TempoGrid.SelectedItem is not TempoChangeRow row)
        {
            ProblemText.Text = "Pick a bar in the list first.";
            return;
        }

        // Enter in the tempo box comes here too, past the grey button.
        if (!row.CanChange)
        {
            ProblemText.Text = "A tempo inside a bar cannot be changed or removed here.";
            return;
        }

        var result = change(row);
        ProblemText.Text = result.Success ? "" : result.Message;
        if (result.Success)
        {
            ShowRows(row.Bar);
            changed();
        }
    }
}
