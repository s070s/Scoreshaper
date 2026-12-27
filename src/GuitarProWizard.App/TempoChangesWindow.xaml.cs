using System.Windows;
using System.Windows.Controls;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>
/// The Tempo changes window (Tools menu): the first bar and every tempo mark, and Change and Remove for a picked mark. TempoChangesWindowState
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
        ShowRows(state.StartRow);
        // The list can scroll to the row only once it is on screen.
        Loaded += (sender, eventArgs) => TempoGrid.ScrollIntoView(TempoGrid.SelectedItem);
        Loaded += (sender, eventArgs) => TempoBox.Focus();
    }

    private void ShowRows(TempoChangeRow? wasPicked)
    {
        TempoGrid.ItemsSource = state.Rows;
        HeadingText.Text = state.Heading;
        var picked = state.RowToPick(wasPicked);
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
            // The red line spoke of the row before.
            ShowProblem("");
        }
    }

    private void OnTempoChanged(object sender, TextChangedEventArgs eventArgs) => DoneText.Text = "";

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

    private void OnTempoKeyDown(object sender, System.Windows.Input.KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == System.Windows.Input.Key.Enter)
        {
            eventArgs.Handled = true;
            OnChangeClick(sender, eventArgs);
        }
    }

    private void OnChangeClick(object sender, RoutedEventArgs eventArgs) => Run(row => state.Edit(row.Bar, TempoBox.Text, row.RatioPosition));

    private void OnRemoveClick(object sender, RoutedEventArgs eventArgs) => Run(row => state.Remove(row.Bar, row.RatioPosition));

    /// <summary>Runs the change on the picked row and, when it worked, shows the new rows and draws the music again; else says why not.</summary>
    private void Run(Func<TempoChangeRow, EditResult> change)
    {
        if (TempoGrid.SelectedItem is not TempoChangeRow row)
        {
            ShowProblem("Pick a bar in the list first.");
            return;
        }

        var result = change(row);
        ShowProblem(result.Success ? "" : result.Message);
        if (result.Success)
        {
            ShowRows(row);
            changed();
            ShowDone(result.Message);
        }
    }
}
