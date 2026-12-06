using System.Windows;
using System.Windows.Input;

namespace GuitarProWizard.App;

/// <summary>
/// The toast of the window (the look is in Toast.xaml): it stays until the close button or Esc, another Show, or Dismiss. The
/// screen calls Dismiss when a run or Delete results starts. The sentence is a live region, so a screen reader speaks it.
/// </summary>
public partial class Toast
{
    public Toast()
    {
        InitializeComponent();
        PreviewKeyDown += OnPreviewKeyDown;
    }

    /// <summary>Raised when Undo is clicked; the toast closes itself.</summary>
    public event EventHandler? UndoClicked;

    /// <summary>Shows one sentence (a toast already showing is replaced); canUndo adds the Undo button.</summary>
    public void Show(string sentence, bool canUndo)
    {
        Sentence.Message = sentence;
        UndoButton.Visibility = canUndo ? Visibility.Visible : Visibility.Collapsed;
        Visibility = Visibility.Visible;
        Motion.FadeIn(this, Motion.EnterTime);
    }

    public void Dismiss() => Visibility = Visibility.Collapsed;

    private void OnUndoClick(object sender, RoutedEventArgs eventArgs)
    {
        Dismiss();
        UndoClicked?.Invoke(this, EventArgs.Empty);
    }

    private void OnCloseClick(object sender, RoutedEventArgs eventArgs) => Dismiss();

    private void OnPreviewKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == Key.Escape)
        {
            Dismiss();
            eventArgs.Handled = true;
        }
    }
}
