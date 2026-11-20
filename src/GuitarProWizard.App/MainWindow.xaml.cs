using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using GuitarProWizard.App.ViewModels;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "The view model is disposed when the window has closed (Closed event).")]
public partial class MainWindow : Window
{
    private readonly MainViewModel viewModel = new();
    private readonly Core.Settings.WindowPlacementStore windowStore = new();

    /// <summary>At this window width or wider, the settings column keeps its full width; narrower windows take the difference from it.</summary>
    private const double DefaultWindowWidth = 1250;

    /// <summary>The settings column's width in MainWindow.xaml.</summary>
    private const double FullSettingsWidth = 540;

    /// <summary>True after the musician chose to close during a run; the window closes when the run has stopped.</summary>
    private bool closeWhenStopped;

    /// <summary>True while a scroll of the Log list waits for the dispatcher, so a burst of lines scrolls once.</summary>
    private bool logScrollQueued;

    public MainWindow()
    {
        InitializeComponent();
        // The version in the title helps when someone asks for help with a problem.
        var version = typeof(MainWindow).Assembly.GetName().Version;
        Title = $"{Core.Settings.ProductInfo.EditionName} {version?.ToString(3)}";
        DataContext = viewModel;
        viewModel.LogLines.CollectionChanged += OnLogLinesChanged;
        // The Log tab opens at the newest line, not at the top.
        LogList.IsVisibleChanged += (_, _) => QueueLogScroll();
        viewModel.PropertyChanged += OnViewModelChanged;
        Closing += OnClosing;
        StateChanged += (_, _) => viewModel.SetWindowMinimised(WindowState == WindowState.Minimized);
        PartStrip.SeekRequested += viewModel.SeekPreview;
        Closed += (_, _) => viewModel.Dispose();
    }

    /// <summary>The window is sized and placed here, once it exists and before it is shown (see WindowPlacementKeeper).</summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowPlacementKeeper.Restore(this, windowStore);
        FitSettingsColumn(Width);
        SizeChanged += (_, sizeEvent) => FitSettingsColumn(sizeEvent.NewSize.Width);
    }

    /// <summary>
    /// A window narrower than the default gives the settings column less room, so the buttons on the right stay whole,
    /// also when the window is made smaller later. The column is never widened, so a width set with the splitter stays.
    /// </summary>
    private void FitSettingsColumn(double windowWidth)
    {
        double room = windowWidth - (DefaultWindowWidth - FullSettingsWidth);
        double current = SettingsColumn.ActualWidth > 0 ? SettingsColumn.ActualWidth : SettingsColumn.Width.Value;
        if (current <= room)
        {
            return;
        }

        SettingsColumn.Width = new GridLength(Math.Max(SettingsColumn.MinWidth, room));
    }

    /// <summary>The Help button opens its menu below itself (a menu outside the window's tree needs its data set here).</summary>
    private void OnHelpButtonClick(object sender, RoutedEventArgs eventArgs)
    {
        if (sender is not System.Windows.Controls.Button { ContextMenu: { } menu } button)
        {
            return;
        }

        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.DataContext = DataContext;
        menu.IsOpen = true;
    }

    /// <summary>
    /// F5 runs Preview and Ctrl+Enter runs Process, wherever the keyboard focus is. This is checked while the key tunnels down,
    /// because a focused button or the results table would otherwise take Enter before a key binding saw it.
    /// </summary>
    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        bool isPreviewKey = e.Key == System.Windows.Input.Key.F5 && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.None;
        bool isProcessKey = e.Key == System.Windows.Input.Key.Enter && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control;
        if (e.IsRepeat || !(isPreviewKey || isProcessKey))
        {
            return;
        }

        e.Handled = true;
        System.Windows.Input.ICommand command = isPreviewKey ? viewModel.PreviewCommand : viewModel.ProcessCommand;
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    /// <summary>Space on the selected row does what the Play button does.</summary>
    private void OnPartsKeyDown(object sender, System.Windows.Input.KeyEventArgs eventArgs)
    {
        if (eventArgs.Key != System.Windows.Input.Key.Space)
        {
            return;
        }

        eventArgs.Handled = true;
        if (viewModel.PlayCommand.CanExecute(null))
        {
            viewModel.PlayCommand.Execute(null);
        }
    }

    /// <summary>Keeps the newest log line in view.</summary>
    private void OnLogLinesChanged(object? sender, NotifyCollectionChangedEventArgs eventArgs) => QueueLogScroll();

    /// <summary>
    /// Scrolling inside the change event lays the list out before the list has taken the change, which ends the program
    /// with "An ItemsControl is inconsistent with its items source". So the scroll waits until the change is finished.
    /// </summary>
    private void QueueLogScroll()
    {
        if (logScrollQueued)
        {
            return;
        }

        logScrollQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, ScrollLogToEnd);
    }

    private void ScrollLogToEnd()
    {
        logScrollQueued = false;
        if (viewModel.LogLines.Count == 0)
        {
            return;
        }

        // ScrollIntoView(item) would jump to the first line with the same text; the end of the list is the end.
        FindScrollViewer(LogList)?.ScrollToEnd();
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject parent)
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is ScrollViewer scrollViewer)
            {
                return scrollViewer;
            }

            var found = FindScrollViewer(child);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    private void OnClosing(object? sender, CancelEventArgs eventArgs)
    {
        // While a run is going, the run question below also covers watching.
        if (viewModel.IsWatching && !viewModel.IsRunning && !closeWhenStopped)
        {
            if (!Dialogs.Confirm("Watching is on. Closing stops it. Close?"))
            {
                eventArgs.Cancel = true;
                return;
            }

            viewModel.ToggleWatchCommand.Execute(null);
        }

        if (!viewModel.IsRunning)
        {
            viewModel.SaveLastSettings();
            WindowPlacementKeeper.Save(this, windowStore);
            return;
        }

        // Closing in the middle of a run would cut files off and lose the report, so stop properly first.
        eventArgs.Cancel = true;
        if (closeWhenStopped)
        {
            return;
        }

        string watchingText = viewModel.IsWatching ? " Watching stops too." : "";
        string question = viewModel.IsMovingResults
            ? "Results are being moved to the Recycle Bin.\n\nStop after the current group of files and close? Files already moved stay in the Recycle Bin."
            : "A run is in progress.\n\nStop it and close when the current songs are finished? Finished files and the report are kept." + watchingText;
        bool stop = Dialogs.Confirm(question);
        if (!stop)
        {
            return;
        }

        if (viewModel.IsWatching)
        {
            viewModel.ToggleWatchCommand.Execute(null);
        }

        closeWhenStopped = true;
        if (!viewModel.IsRunning)
        {
            // The run ended while the question was open, so there is nothing left to stop.
            Dispatcher.BeginInvoke(Close);
            return;
        }

        viewModel.CancelCommand.Execute(null);
    }

    /// <summary>A double-click on the log's "Report saved in ..." line opens that report folder.</summary>
    private void OnLogDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs eventArgs)
    {
        if (LogList.SelectedItem is not string line || !line.StartsWith(MainViewModel.ReportSavedPrefix, StringComparison.Ordinal))
        {
            return;
        }

        string folder = line[MainViewModel.ReportSavedPrefix.Length..];
        string problem = Directory.Exists(folder) ? Dialogs.OpenFolder(folder, "the report folder") : "The report folder does not exist any more.";
        if (problem.Length > 0)
        {
            Dialogs.ShowProblem(problem);
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(MainViewModel.RunNotice))
        {
            ShowRunNotice();
            AnnounceChangeOf(RunNoticeText);
        }

        if (eventArgs.PropertyName == nameof(MainViewModel.RunSizeNotice))
        {
            AnnounceChangeOf(RunSizeNoticeText);
        }

        if (eventArgs.PropertyName == nameof(MainViewModel.IsWatching) && viewModel.IsWatching)
        {
            AnnounceChangeOf(WatchingNoticeText);
        }

        if (eventArgs.PropertyName == nameof(MainViewModel.IsStopping) && viewModel.IsStopping)
        {
            AnnounceChangeOf(StoppingNoticeText);
        }

        if (eventArgs.PropertyName == nameof(MainViewModel.IsRunning) && !IsKeyboardFocusWithin)
        {
            // A focused control that greys out at the start of a run takes the keyboard focus away; keep it in this window.
            Focus();
        }

        bool runEnded = eventArgs.PropertyName == nameof(MainViewModel.IsRunning) && !viewModel.IsRunning;
        if (runEnded)
        {
            AnnounceRunEnd();
        }

        if (runEnded && closeWhenStopped)
        {
            // Close after the run has finished updating the window.
            Dispatcher.BeginInvoke(Close);
        }
    }

    /// <summary>Tells a screen reader that the text of a live region (a notice) has changed; it speaks it at the next pause.</summary>
    private void AnnounceChangeOf(FrameworkElement notice)
    {
        // The text is set by its binding after this event, so the announcement waits until the text has changed.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            if (notice.IsVisible)
            {
                UIElementAutomationPeer.CreatePeerForElement(notice)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        });
    }

    /// <summary>The end of a run is told to a screen reader in one sentence, for example "10 songs. Done 9. Failed 1."</summary>
    private void AnnounceRunEnd()
    {
        if (!viewModel.ShowCounts)
        {
            return;
        }

        string summary = $"{viewModel.CardTitle}. {viewModel.DoneLabel} {viewModel.SuccessfulCount}. Failed {viewModel.FailedCount}.";
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            UIElementAutomationPeer.CreatePeerForElement(CardTitleText)?.RaiseNotificationEvent(
                AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.ImportantMostRecent, summary, "RunFinished"));
    }

    /// <summary>The first sentence of a run notice is bold; the store address in it becomes a link inside its sentence; no other text is turned into a link.</summary>
    private void ShowRunNotice()
    {
        string notice = viewModel.RunNotice;
        RunNoticeText.Inlines.Clear();
        int headEnd = FirstSentenceEnd(notice);
        AddNoticeText(notice[..headEnd], isBold: true);
        AddNoticeText(notice[headEnd..], isBold: false);
    }

    /// <summary>The end of the first sentence: after its full stop, or at the end of its line, or of the whole text.</summary>
    private static int FirstSentenceEnd(string notice)
    {
        int stop = notice.IndexOf(". ", StringComparison.Ordinal);
        int lineEnd = notice.IndexOfAny(['\r', '\n']);
        if (stop >= 0 && (lineEnd < 0 || stop < lineEnd))
        {
            return stop + 1;
        }

        return lineEnd >= 0 ? lineEnd : notice.Length;
    }

    private void AddNoticeText(string text, bool isBold)
    {
        int position = 0;
        int found;
        while ((found = text.IndexOf(ProductInfo.StoreLink, position, StringComparison.Ordinal)) >= 0)
        {
            AddNoticeRun(new Run(text[position..found]), isBold);
            var link = new Hyperlink(new Run(ProductInfo.StoreLink)) { NavigateUri = new Uri(ProductInfo.StoreLink), ToolTip = "Opens this page in your web browser." };
            link.RequestNavigate += OnNoticeLinkClick;
            RunNoticeText.Inlines.Add(link);
            position = found + ProductInfo.StoreLink.Length;
        }

        AddNoticeRun(new Run(text[position..]), isBold);
    }

    private void AddNoticeRun(Run run, bool isBold)
    {
        run.FontWeight = isBold ? FontWeights.SemiBold : FontWeights.Normal;
        RunNoticeText.Inlines.Add(run);
    }

    private static void OnNoticeLinkClick(object sender, System.Windows.Navigation.RequestNavigateEventArgs eventArgs)
    {
        eventArgs.Handled = true;
        string problem = HelpTexts.OpenWithWindows(ProductInfo.StoreLink);
        if (problem.Length > 0)
        {
            Dialogs.ShowProblem(problem);
        }
    }
}
