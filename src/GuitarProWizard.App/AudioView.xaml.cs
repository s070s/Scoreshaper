using System.Windows;
using System.Windows.Controls;
using GuitarProWizard.App.ViewModels;

namespace GuitarProWizard.App;

/// <summary>The Audio area of the window (see AudioView.xaml): looks for the add-on the first time it is shown.</summary>
public partial class AudioView : UserControl
{
    public AudioView()
    {
        InitializeComponent();
        IsVisibleChanged += OnVisibleChanged;
    }

    private void OnSoundDragOver(object sender, DragEventArgs eventArgs)
    {
        eventArgs.Effects = eventArgs.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        eventArgs.Handled = true;
    }

    private void OnSoundDrop(object sender, DragEventArgs eventArgs)
    {
        if (eventArgs.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths && DataContext is MainViewModel model)
        {
            model.Audio.DropFile(paths[0]);
        }

        eventArgs.Handled = true;
    }

    private void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (IsVisible && DataContext is MainViewModel model)
        {
            model.Audio.Shown();
        }
    }
}
