using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using GuitarProWizard.App.ViewModels;

namespace GuitarProWizard.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel viewModel = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.LogLines.CollectionChanged += OnLogLinesChanged;
        Closing += OnClosing;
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
        viewModel.SaveLastSettings();
    }
}
