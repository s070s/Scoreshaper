using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GuitarProWizard.App.ViewModels;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.App;

/// <summary>
/// The piano roll of the Editor (see PianoRollView.xaml): passes its size, wheel, mouse buttons and mouse position to the view model, which
/// holds the rules. A drag keeps the mouse captured, so it goes on outside the roll (BR-GL48). A middle-button drag moves the view.
/// </summary>
public partial class PianoRollView : UserControl
{
    public PianoRollView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private PianoRollViewModel? Model => DataContext as PianoRollViewModel;

    /// <summary>
    /// The roll's own keys while it has the keyboard. During a drag: Esc and Ctrl+Z cancel it (BR-GE43, GE44) and Space plays while the drag goes on
    /// (BR-GE20). Else Ctrl+Plus and Ctrl+Minus zoom the roll in time (BR-GA42). False when the key is not one of the roll's.
    /// </summary>
    public bool HandleKey(KeyEventArgs eventArgs)
    {
        if (Model is not { } model)
        {
            return false;
        }

        if (model.IsGestureActive)
        {
            return HandleKeyDuringDrag(eventArgs, model);
        }

        if (Keyboard.Modifiers != ModifierKeys.Control)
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

    private bool HandleKeyDuringDrag(KeyEventArgs eventArgs, PianoRollViewModel model)
    {
        var modifiers = Keyboard.Modifiers;
        bool isUndo = eventArgs.Key == Key.Z && modifiers == ModifierKeys.Control;
        if (eventArgs.Key == Key.Escape || isUndo)
        {
            model.CancelGesture();
            Surface.ReleaseMouseCapture();
            return true;
        }

        if (eventArgs.Key == Key.Space)
        {
            return model.PressEditorKey(eventArgs.Key.ToString(), modifiers.HasFlag(ModifierKeys.Control), modifiers.HasFlag(ModifierKeys.Shift));
        }

        return false;
    }

    private static RollModifiers CurrentModifiers()
    {
        var keys = Keyboard.Modifiers;
        var modifiers = RollModifiers.None;
        if (keys.HasFlag(ModifierKeys.Shift))
        {
            modifiers |= RollModifiers.Shift;
        }

        if (keys.HasFlag(ModifierKeys.Control))
        {
            modifiers |= RollModifiers.Ctrl;
        }

        if (keys.HasFlag(ModifierKeys.Alt))
        {
            modifiers |= RollModifiers.Alt;
        }

        return modifiers;
    }

    private static RollButton? RollButtonOf(MouseButton button) => button switch
    {
        MouseButton.Left => RollButton.Left,
        MouseButton.Right => RollButton.Right,
        _ => null,
    };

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
        if (Model is not { } model || model.IsPanning)
        {
            return;
        }

        var point = eventArgs.GetPosition(Surface);
        if (eventArgs.ChangedButton == MouseButton.Middle)
        {
            if (!model.IsGestureActive)
            {
                Surface.CaptureMouse();
                model.BeginPan(point.X, point.Y);
            }

            eventArgs.Handled = true;
            return;
        }

        if (RollButtonOf(eventArgs.ChangedButton) is not { } button)
        {
            return;
        }

        bool isActive = model.MouseDown(point.X, point.Y, button, CurrentModifiers(), eventArgs.ClickCount);
        if (isActive)
        {
            Surface.CaptureMouse();
        }
        else
        {
            Surface.ReleaseMouseCapture();
        }

        eventArgs.Handled = true;
    }

    private void OnSurfaceMouseMove(object sender, MouseEventArgs eventArgs)
    {
        if (Model is not { } model)
        {
            return;
        }

        var point = eventArgs.GetPosition(Surface);
        if (model.IsPanning)
        {
            model.PanTo(point.X, point.Y);
            return;
        }

        model.MouseMove(point.X, point.Y, CurrentModifiers());
    }

    private void OnSurfaceMouseUp(object sender, MouseButtonEventArgs eventArgs)
    {
        if (Model is not { } model)
        {
            return;
        }

        if (eventArgs.ChangedButton == MouseButton.Middle)
        {
            if (model.IsPanning)
            {
                Surface.ReleaseMouseCapture();
                model.EndPan();
            }

            return;
        }

        if (RollButtonOf(eventArgs.ChangedButton) is not { } button)
        {
            return;
        }

        var point = eventArgs.GetPosition(Surface);
        model.MouseUp(point.X, point.Y, button);
        if (!model.IsGestureActive)
        {
            Surface.ReleaseMouseCapture();
        }

        eventArgs.Handled = true;
    }

    /// <summary>The mouse was taken away (Alt+Tab, a window on top): the drag is cancelled and nothing is done (BR-GL49).</summary>
    private void OnSurfaceLostCapture(object sender, MouseEventArgs eventArgs)
    {
        Model?.CancelGesture();
        Model?.EndPan();
    }

    /// <summary>The keyboard left the roll during a drag (Alt+Tab): the drag is cancelled (BR-GL49).</summary>
    private void OnKeyboardFocusWithinChanged(object sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (!IsKeyboardFocusWithin && Model is { IsGestureActive: true } model)
        {
            model.CancelGesture();
            Surface.ReleaseMouseCapture();
        }
    }

    private void OnSurfaceMouseLeave(object sender, MouseEventArgs eventArgs)
    {
        if (Model is { IsGestureActive: false } model)
        {
            model.HoverEnd();
        }
    }

    // ----- Menus -----

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.OldValue is PianoRollViewModel old)
        {
            old.MenuRequested -= OnMenuRequested;
        }

        if (eventArgs.NewValue is PianoRollViewModel current)
        {
            current.MenuRequested += OnMenuRequested;
        }
    }

    /// <summary>The menu opens after the mouse button is fully up, so the capture of the drag never fights the menu's own.</summary>
    private void OnMenuRequested(IReadOnlyList<RollMenuLine> lines) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => ShowMenu(lines));

    private void ShowMenu(IReadOnlyList<RollMenuLine> lines)
    {
        if (lines.Count == 0)
        {
            return;
        }

        var menu = new ContextMenu { Style = (Style)FindResource("IconContextMenu"), PlacementTarget = Surface, Placement = PlacementMode.MousePoint };
        lines.ToList().ForEach(line => menu.Items.Add(MenuItemOf(line)));
        menu.IsOpen = true;
    }

    private MenuItem MenuItemOf(RollMenuLine line)
    {
        var item = new MenuItem { Header = line.Label, InputGestureText = line.Shortcut, IsChecked = line.IsChecked, Style = (Style)FindResource("IconMenuItem") };
        if (line.Children is null)
        {
            item.Click += (sender, eventArgs) => Model?.RunMenuLine(line);
            return item;
        }

        line.Children.ToList().ForEach(child => item.Items.Add(MenuItemOf(child)));
        return item;
    }
}
