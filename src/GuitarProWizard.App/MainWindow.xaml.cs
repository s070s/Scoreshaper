using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Text.RegularExpressions;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using GuitarProWizard.App.ViewModels;

namespace GuitarProWizard.App;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "The view model is disposed when the window has closed (Closed event).")]
public partial class MainWindow : Window
{
    private readonly MainViewModel viewModel = new();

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
        if (!viewModel.IsRunning)
        {
            viewModel.SaveLastSettings();
            return;
        }

        // Closing in the middle of a run would cut files off and lose the report, so stop properly first.
        eventArgs.Cancel = true;
        if (closeWhenStopped)
        {
            return;
        }

        bool stop = Dialogs.Confirm("A run is in progress.\n\nStop it and close when the current songs are finished? " +
            "Finished files and the report are kept.");
        if (!stop)
        {
            return;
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

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName == nameof(MainViewModel.RunNotice))
        {
            ShowRunNotice();
        }

        bool runEnded = eventArgs.PropertyName == nameof(MainViewModel.IsRunning) && !viewModel.IsRunning;
        if (runEnded && closeWhenStopped)
        {
            // Close after the run has finished updating the window.
            Dispatcher.BeginInvoke(Close);
        }
    }

    /// <summary>A web address in a run notice becomes a link inside its sentence.</summary>
    [GeneratedRegex(@"https?://\S*[A-Za-z0-9/]")]
    private static partial Regex WebAddress();

    private void ShowRunNotice()
    {
        string notice = viewModel.RunNotice;
        RunNoticeText.Inlines.Clear();
        int position = 0;
        foreach (Match address in WebAddress().Matches(notice))
        {
            RunNoticeText.Inlines.Add(new Run(notice[position..address.Index]));
            var link = new Hyperlink(new Run(address.Value)) { NavigateUri = new Uri(address.Value), ToolTip = "Opens this page in your web browser." };
            link.RequestNavigate += OnNoticeLinkClick;
            RunNoticeText.Inlines.Add(link);
            position = address.Index + address.Length;
        }

        RunNoticeText.Inlines.Add(new Run(notice[position..]));
    }

    private static void OnNoticeLinkClick(object sender, System.Windows.Navigation.RequestNavigateEventArgs eventArgs)
    {
        eventArgs.Handled = true;
        string problem = HelpTexts.OpenWithWindows(eventArgs.Uri.AbsoluteUri);
        if (problem.Length > 0)
        {
            Dialogs.ShowProblem(problem);
        }
    }
}
