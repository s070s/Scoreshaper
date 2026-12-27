using System.Windows;
using System.Windows.Controls;
using GuitarProWizard.App.ViewModels;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Layout;

namespace GuitarProWizard.App;

/// <summary>The Audio area of the window (see AudioView.xaml): looks for the add-on the first time it is shown.</summary>
public partial class AudioView : UserControl
{
    public AudioView()
    {
        InitializeComponent();
        IsVisibleChanged += OnVisibleChanged;
    }

    /// <summary>A smaller window gives the list of stages a narrower column (WindowLayout has the widths).</summary>
    public void ApplyLayout(LayoutMode mode) => StagesColumn.Width = new GridLength(WindowLayout.StagesWidth(mode));

    private void OnSoundDragOver(object sender, DragEventArgs eventArgs)
    {
        eventArgs.Effects = eventArgs.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        eventArgs.Handled = true;
    }

    private void OnSoundDragEnter(object sender, DragEventArgs eventArgs) =>
        DropHighlight.Show(SoundFileBox, eventArgs.Data.GetDataPresent(DataFormats.FileDrop));

    private void OnSoundDragLeave(object sender, DragEventArgs eventArgs) => DropHighlight.Show(SoundFileBox, isOver: false);

    private void OnSoundDrop(object sender, DragEventArgs eventArgs)
    {
        DropHighlight.Show(SoundFileBox, isOver: false);
        if (eventArgs.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths && DataContext is MainViewModel model)
        {
            var (first, sentence) = DroppedFiles.Take(paths);
            model.Audio.DropFile(first, sentence);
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
