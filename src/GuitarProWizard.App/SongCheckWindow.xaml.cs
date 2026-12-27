using System.Windows;
using System.Windows.Controls;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>
/// The Song check window (Check menu): the problems of the song, one line each with its kind, track, bar and voice. A click on a line moves the cursor to the note at fault
/// (<paramref name="goTo"/> shows it); Fix all adds and takes off rests as one undo step (<paramref name="fixedAll"/> draws the music again). SongCheckWindowState does the work.
/// </summary>
public partial class SongCheckWindow : Window
{
    private readonly SongCheckWindowState state;
    private readonly Action goTo;
    private readonly Action<EditResult> fixedAll;

    public SongCheckWindow(SongCheckWindowState state, Action goTo, Action<EditResult> fixedAll)
    {
        this.state = state;
        this.goTo = goTo;
        this.fixedAll = fixedAll;
        InitializeComponent();
        ShowRows();
        // Not chosen: a chosen row jumps to its bar.
        Loaded += (sender, eventArgs) => FirstFocus.Row(ProblemGrid);
    }

    private void ShowRows()
    {
        ProblemGrid.ItemsSource = state.Rows;
        HeadingText.Text = state.Heading;
        FixButton.IsEnabled = state.CanFix;
    }

    private void OnRowPicked(object sender, SelectionChangedEventArgs eventArgs)
    {
        if (ProblemGrid.SelectedItem is SongCheckRow row)
        {
            state.GoTo(row);
            goTo();
        }
    }

    private void OnFixAllClick(object sender, RoutedEventArgs eventArgs)
    {
        var result = state.FixAll();
        MessageText.Text = result.Success ? "" : result.Message;
        ShowRows();
        fixedAll(result);
        // Fix all switches itself off when nothing is left; the keyboard goes on to Close.
        if (!FixButton.IsEnabled)
        {
            CloseButton.Focus();
        }
    }
}
