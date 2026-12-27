using System.Collections.Specialized;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GuitarProWizard.App.ViewModels;
using GuitarProWizard.Core.Help;

namespace GuitarProWizard.App;

/// <summary>The Log page: the log of the run with Copy and Open report folder. It stays open and follows the log while a run goes on.</summary>
public partial class DetailsWindow : Window
{
    private readonly MainViewModel viewModel;

    /// <summary>True while a scroll of the log list waits for the dispatcher, so a burst of lines scrolls once.</summary>
    private bool scrollQueued;

    /// <summary>Whether the reader stood at the end before the lines that wait to be shown; only then is the end followed.</summary>
    private bool wasAtEnd = true;

    /// <summary>Old lines taken off the top since the last scroll: a reader who is not at the end is moved back by as many.</summary>
    private int linesTakenAway;

    public DetailsWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        this.viewModel = viewModel;
        DataContext = viewModel;
        viewModel.LogLines.CollectionChanged += OnLogLinesChanged;
        // The page opens at the newest line, not at the top.
        Loaded += (_, _) => QueueScroll();
        Loaded += (_, _) => LogList.Focus();
        Closed += (_, _) => viewModel.LogLines.CollectionChanged -= OnLogLinesChanged;
    }

    private void OnLogLinesChanged(object? sender, NotifyCollectionChangedEventArgs eventArgs)
    {
        // Asked at the first change only: once lines wait for the layout, the list's end is out of date.
        if (!scrollQueued)
        {
            wasAtEnd = IsAtEnd();
        }

        if (eventArgs is { Action: NotifyCollectionChangedAction.Remove, OldStartingIndex: 0, OldItems: { } removed })
        {
            linesTakenAway += removed.Count;
        }

        QueueScroll();
    }

    private bool IsAtEnd()
    {
        var viewer = FindScrollViewer(LogList);
        return viewer is null || LogFollow.IsAtEnd(viewer.VerticalOffset, viewer.ViewportHeight, viewer.ExtentHeight);
    }

    /// <summary>
    /// Scrolling inside the change event lays the list out before the list has taken the change, which ends the program
    /// with "An ItemsControl is inconsistent with its items source". So the scroll waits until the change is finished.
    /// </summary>
    private void QueueScroll()
    {
        if (scrollQueued)
        {
            return;
        }

        scrollQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, Follow);
    }

    private void Follow()
    {
        scrollQueued = false;
        int removed = linesTakenAway;
        linesTakenAway = 0;
        if (viewModel.LogLines.Count == 0 || FindScrollViewer(LogList) is not { } viewer)
        {
            return;
        }

        if (wasAtEnd)
        {
            // ScrollIntoView(item) would jump to the first line with the same text; the end of the list is the end.
            viewer.ScrollToEnd();
            return;
        }

        // The list counts in lines, so the reader stays on the line they were reading.
        viewer.ScrollToVerticalOffset(viewer.VerticalOffset - removed);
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

    /// <summary>The Log is shown beside the app (Show, not ShowDialog): a Cancel button ends only a modal window by itself, so Close and Esc close it here.</summary>
    private void OnCloseClick(object sender, RoutedEventArgs eventArgs) => Close();

    /// <summary>Copies every line of the log and shows "Copied" on the button; another program may hold the clipboard, then the buyer is told to try again.</summary>
    private void OnCopyClick(object sender, RoutedEventArgs eventArgs)
    {
        Dialogs.CopyText(string.Join(Environment.NewLine, viewModel.LogLines), (Button)sender);
    }

    /// <summary>A double-click on the log's "Report saved in ..." line opens that report folder.</summary>
    private void OnLogDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs eventArgs)
    {
        // Only a double click on the line itself: not one on the scroll bar while that line happens to be chosen.
        if (ClickedRow.OfLeftClick(LogList, eventArgs) is not string line || !line.StartsWith(MainViewModel.ReportSavedPrefix, StringComparison.Ordinal))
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
}
