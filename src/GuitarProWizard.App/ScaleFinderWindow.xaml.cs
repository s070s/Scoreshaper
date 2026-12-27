using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.App;

/// <summary>
/// The Find scale of selection window (Tools, Harmony): the best scales for the selected notes, from <see cref="ScaleFinderState"/>. A click on a line, or Enter on it, gives that scale and its
/// root to <paramref name="chosen"/> (the Fretboard pane shows it) and closes the window; nothing in the song changes.
/// </summary>
public partial class ScaleFinderWindow : Window
{
    private readonly Action<ScaleChoice> chosen;

    public ScaleFinderWindow(ScaleFinderState state, Action<ScaleChoice> chosen)
    {
        this.chosen = chosen;
        InitializeComponent();
        HeadingText.Text = state.Heading;
        FitList.ItemsSource = state.Fits;
        // A chosen line runs nothing, so the arrows go on from the first one at once.
        FitList.SelectedIndex = 0;
        Loaded += (sender, eventArgs) => FirstFocus.Row(FitList);
    }

    private void OnLineClick(object sender, MouseButtonEventArgs eventArgs)
    {
        if (sender is ListBoxItem { DataContext: ScaleFit fit })
        {
            Choose(fit);
        }
    }

    /// <summary>Enter on a line chooses it, as the Chord library does: without it the window could only be used with a mouse.</summary>
    private void OnListKeyDown(object sender, KeyEventArgs eventArgs)
    {
        // Tab gives a line the keyboard without choosing it, so the line that has the keyboard counts first.
        if (eventArgs.Key == Key.Enter && (eventArgs.OriginalSource is ListBoxItem line ? line.DataContext : FitList.SelectedItem) is ScaleFit fit)
        {
            eventArgs.Handled = true;
            Choose(fit);
        }
    }

    private void Choose(ScaleFit fit)
    {
        chosen(fit.Choice);
        Close();
    }
}
