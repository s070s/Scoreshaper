using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GuitarProWizard.App.ViewModels;

namespace GuitarProWizard.App;

/// <summary>The piano roll of the Editor (see PianoRollView.xaml): passes its size, wheel, middle-button drag and mouse position to the view model. A click only takes the keyboard.</summary>
public partial class PianoRollView : UserControl
{
    public PianoRollView()
    {
        InitializeComponent();
    }

    private PianoRollViewModel? Model => DataContext as PianoRollViewModel;

    /// <summary>Ctrl+Plus and Ctrl+Minus zoom the roll in time while it has the keyboard (BR-GA42). False when the key is not one of the roll's.</summary>
    public bool HandleKey(KeyEventArgs eventArgs)
    {
        var modifiers = Keyboard.Modifiers;
        if (modifiers != ModifierKeys.Control || Model is not { } model)
        {
            return false;
        }

        bool zoomsIn = eventArgs.Key is Key.OemPlus or Key.Add;
        bool zoomsOut = eventArgs.Key is Key.OemMinus or Key.Subtract;
        if (!zoomsIn && !zoomsOut)
        {
            return false;
        }

        model.ZoomTime(zoomsIn);
        return true;
    }

    private void OnSurfaceSizeChanged(object sender, SizeChangedEventArgs eventArgs) =>
        Model?.SetSize(Surface.ActualWidth, Surface.ActualHeight, VisualTreeHelper.GetDpi(this).DpiScaleX);

    private void OnSurfaceWheel(object sender, MouseWheelEventArgs eventArgs)
    {
        if (Model is not { } model)
        {
            return;
        }

        var point = eventArgs.GetPosition(Surface);
        var modifiers = Keyboard.Modifiers;
        model.Wheel(eventArgs.Delta, point.X, point.Y, modifiers.HasFlag(ModifierKeys.Shift), modifiers.HasFlag(ModifierKeys.Control), modifiers.HasFlag(ModifierKeys.Alt));
        eventArgs.Handled = true;
    }

    private void OnSurfaceMouseDown(object sender, MouseButtonEventArgs eventArgs)
    {
        Focus();
        if (eventArgs.ChangedButton != MouseButton.Middle)
        {
            return;
        }

        var point = eventArgs.GetPosition(Surface);
        Surface.CaptureMouse();
        Model?.BeginPan(point.X, point.Y);
        eventArgs.Handled = true;
    }

    private void OnSurfaceMouseMove(object sender, MouseEventArgs eventArgs)
    {
        var point = eventArgs.GetPosition(Surface);
        if (Surface.IsMouseCaptured)
        {
            Model?.PanTo(point.X, point.Y);
            return;
        }

        Model?.HoverAt(point.X, point.Y);
    }

    private void OnSurfaceMouseUp(object sender, MouseButtonEventArgs eventArgs)
    {
        if (eventArgs.ChangedButton != MouseButton.Middle)
        {
            return;
        }

        Surface.ReleaseMouseCapture();
        Model?.EndPan();
    }

    private void OnSurfaceMouseLeave(object sender, MouseEventArgs eventArgs) => Model?.HoverEnd();
}
