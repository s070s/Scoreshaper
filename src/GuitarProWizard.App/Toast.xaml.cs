using System.Windows;
using System.Windows.Input;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

/// <summary>
/// The toast of the window (the look is in Toast.xaml): it stays until the close button or Esc, another Show, or Dismiss. The
/// screen calls Dismiss when a run or Delete results starts. A note that covers an Undo offer gives it back when it goes
/// (<see cref="ToastMessages"/>). The sentence is a live region, so a screen reader speaks it.
/// </summary>
public partial class Toast
{
    private readonly ToastMessages messages = new();
    private readonly ReturnPlace keyboard = new(() => Application.Current.MainWindow);

    public Toast()
    {
        InitializeComponent();
        PreviewKeyDown += OnPreviewKeyDown;
        PreviewGotKeyboardFocus += (_, _) => RememberWhereTheKeyboardWas();
    }

    /// <summary>Raised when Undo is clicked; the toast closes itself.</summary>
    public event EventHandler? UndoClicked;

    /// <summary>Shows one sentence (a toast already showing is replaced); canUndo adds the Undo button.</summary>
    public void Show(string sentence, bool canUndo)
    {
        messages.Show(sentence, canUndo);
        ShowTheMessage();
    }

    /// <summary>What the note told about is over: the note goes, an Undo offer stays or comes back.</summary>
    public void EndNote()
    {
        if (messages.IsShowing && !messages.CanUndo)
        {
            messages.EndNote();
            ShowTheMessage();
        }
    }

    /// <summary>Takes the message and any Undo offer away.</summary>
    public void Dismiss()
    {
        messages.Clear();
        ShowTheMessage();
    }

    private void ShowTheMessage()
    {
        if (!messages.IsShowing)
        {
            // Hiding the part that has the keyboard would leave it nowhere.
            if (IsKeyboardFocusWithin)
            {
                keyboard.GiveBack(closedForArea: false);
            }

            Visibility = Visibility.Collapsed;
            return;
        }

        Sentence.Message = messages.Sentence;
        UndoButton.Visibility = messages.CanUndo ? Visibility.Visible : Visibility.Collapsed;
        Visibility = Visibility.Visible;
        Motion.FadeIn(this, Motion.EnterTime);
    }

    // Before the keyboard comes into the toast, the element that has it now is the one to give it back to.
    private void RememberWhereTheKeyboardWas()
    {
        if (!IsKeyboardFocusWithin)
        {
            keyboard.Remember();
        }
    }

    private void OnUndoClick(object sender, RoutedEventArgs eventArgs)
    {
        Dismiss();
        UndoClicked?.Invoke(this, EventArgs.Empty);
    }

    private void OnCloseClick(object sender, RoutedEventArgs eventArgs) => Close();

    private void Close()
    {
        messages.Close();
        ShowTheMessage();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == Key.Escape)
        {
            Close();
            eventArgs.Handled = true;
        }
    }
}
