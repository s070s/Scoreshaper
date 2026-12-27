using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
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
            AfterDrop.Run(this, () => SoundFileBox.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)), () => model.Audio.DropFile(first, sentence));
        }

        eventArgs.Handled = true;
    }

    private void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (IsVisible && DataContext is MainViewModel model)
        {
            model.Audio.Shown();
            model.Audio.PropertyChanged -= OnAudioChanged;
            model.Audio.PropertyChanged += OnAudioChanged;
        }
    }

    // A page that goes away takes the keyboard with it; it goes to the new page's button. A keyboard elsewhere stays there.
    private void OnAudioChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName != nameof(AudioViewModel.Page) || sender is not AudioViewModel audio || !IsKeyboardFocusWithin)
        {
            return;
        }

        Button next = audio.Page switch
        {
            AudioPage.Working => StopJobButton,
            AudioPage.Finished => CheckNotesButton,
            _ => FindNotesButton,
        };
        // Background: after the layout pass has shown the new page.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => FocusWhenKeysAreUp(next));
    }

    // A button that gets the keyboard while Enter or Space is still down would be pressed by it.
    private void FocusWhenKeysAreUp(Button button)
    {
        var window = Window.GetWindow(this);
        if (window is null || (!Keyboard.IsKeyDown(Key.Enter) && !Keyboard.IsKeyDown(Key.Space)))
        {
            button.Focus();
            return;
        }

        void OnKeyUp(object sender, KeyEventArgs eventArgs)
        {
            window.PreviewKeyUp -= OnKeyUp;
            button.Focus();
        }

        window.PreviewKeyUp += OnKeyUp;
    }
}
