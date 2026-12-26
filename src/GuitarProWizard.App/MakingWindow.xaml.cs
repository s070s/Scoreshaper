using System.ComponentModel;
using System.Runtime.ExceptionServices;
using System.Windows;

namespace GuitarProWizard.App;

/// <summary>
/// The small window over the app while the pages of Print or the files of Export are made on a pool thread: a progress line and Cancel.
/// Cancel, Escape and the close button ask the work to stop, and the window closes when it has.
/// </summary>
public partial class MakingWindow : Window
{
    private readonly Action<Action<string>, CancellationToken> work;
    private Action? stopWork;
    private bool isDone;

    /// <summary>The error the work ended with, for the caller to throw; null when it ended well.</summary>
    public ExceptionDispatchInfo? Failure { get; private set; }

    public MakingWindow(string title, Action<Action<string>, CancellationToken> work)
    {
        this.work = work;
        InitializeComponent();
        Title = title;
    }

    private async void OnContentRendered(object? sender, EventArgs eventArgs)
    {
        void Show(string line) => _ = Dispatcher.BeginInvoke(() => ShowLine(line));
        using var source = new CancellationTokenSource();
        stopWork = source.Cancel;
        var token = source.Token;
        try
        {
            await Task.Run(() => work(Show, token));
        }
        catch (Exception error)
        {
            Failure = ExceptionDispatchInfo.Capture(error);
        }

        isDone = true;
        stopWork = null;
        Close();
    }

    private void ShowLine(string line)
    {
        // A line that was on its way when Cancel was pressed does not take "Stopping…" away.
        if (CancelButton.IsEnabled)
        {
            ProgressText.Text = line;
        }
    }

    private void OnClosing(object? sender, CancelEventArgs eventArgs)
    {
        if (isDone)
        {
            return;
        }

        eventArgs.Cancel = true;
        stopWork?.Invoke();
        CancelButton.IsEnabled = false;
        ProgressText.Text = "Stopping…";
    }
}
