using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GuitarProWizard.App.ViewModels;

namespace GuitarProWizard.App;

/// <summary>The Editor area of the window (see EditorView.xaml): passes the music area's size, wheel, clicks and page keys to the view model.</summary>
public partial class EditorView : UserControl
{
    private const int WheelNotch = 120;

    private int wheelRemainder;

    public EditorView()
    {
        InitializeComponent();
        Loaded += (_, _) => SendSize();
    }

    private EditorViewModel? Model => MusicArea.DataContext as EditorViewModel;

    private void OnMusicAreaSizeChanged(object sender, SizeChangedEventArgs eventArgs) => SendSize();

    private void SendSize()
    {
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Model?.SetViewport(MusicArea.ActualWidth * scale, MusicArea.ActualHeight * scale, scale);
    }

    /// <summary>The wheel scrolls one line a notch (a touchpad sends small steps, which add up); with Ctrl it zooms.</summary>
    private void OnMusicWheel(object sender, MouseWheelEventArgs eventArgs)
    {
        wheelRemainder -= eventArgs.Delta;
        int notches = wheelRemainder / WheelNotch;
        if (notches == 0)
        {
            return;
        }

        wheelRemainder -= notches * WheelNotch;
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            Model?.ChangeZoom(-Math.Sign(notches));
        }
        else
        {
            Model?.ScrollLines(notches);
        }

        eventArgs.Handled = true;
    }

    private void OnMusicClick(object sender, MouseButtonEventArgs eventArgs)
    {
        MusicArea.Focus();
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Point point = eventArgs.GetPosition(MusicArea);
        Model?.ClickAt(point.X * scale, point.Y * scale);
    }

    private void OnMusicKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == Key.PageDown)
        {
            Model?.PageDownCommand.Execute(null);
        }
        else if (eventArgs.Key == Key.PageUp)
        {
            Model?.PageUpCommand.Execute(null);
        }
        else
        {
            return;
        }

        eventArgs.Handled = true;
    }
}
