using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.App;

/// <summary>
/// The Find scale of selection window (Tools, Harmony): the best scales for the selected notes, from <see cref="ScaleFinderState"/>. A click on a line gives that scale and its root to
/// <paramref name="chosen"/> (the Fretboard pane shows it) and closes the window; nothing in the song changes.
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
    }

    private void OnLineClick(object sender, MouseButtonEventArgs eventArgs)
    {
        if (sender is ListBoxItem { DataContext: ScaleFit fit })
        {
            chosen(fit.Choice);
            Close();
        }
    }
}
