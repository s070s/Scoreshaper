using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using GuitarProWizard.App.ViewModels;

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

    public MainWindow()
    {
        InitializeComponent();
        // The version in the title helps when someone asks for help with a problem.
        var version = typeof(MainWindow).Assembly.GetName().Version;
        Title = $"{Core.Settings.ProductInfo.EditionName} {version?.ToString(3)}";
        DataContext = viewModel;
        viewModel.LogLines.CollectionChanged += OnLogLinesChanged;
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
    private void OnLogLinesChanged(object? sender, NotifyCollectionChangedEventArgs eventArgs)
    {
        if (viewModel.LogLines.Count == 0)
        {
            return;
        }

        LogList.ScrollIntoView(viewModel.LogLines[^1]);
    }

    private void OnClosing(object? sender, CancelEventArgs eventArgs)
    {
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
        bool runEnded = eventArgs.PropertyName == nameof(MainViewModel.IsRunning) && !viewModel.IsRunning;
        if (runEnded && closeWhenStopped)
        {
            // Close after the run has finished updating the window.
            Dispatcher.BeginInvoke(Close);
        }
    }
}
