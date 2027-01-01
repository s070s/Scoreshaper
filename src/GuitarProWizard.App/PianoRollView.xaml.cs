using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GuitarProWizard.App.ViewModels;
using GuitarProWizard.Core.Editing;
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
        PopupKeyboard.Watch(KeysPopup, () => Focus());
        PopupKeyboard.Watch(OffScalePopup, () => Focus());
        DataContextChanged += OnDataContextChanged;
        KeyUp += OnRollKeyUp;
        // Also the keys another handler took: Ctrl, Shift and Alt change what a drag under way will do.
        AddHandler(KeyDownEvent, new KeyEventHandler(OnModifierKeyChanged), handledEventsToo: true);
        AddHandler(KeyUpEvent, new KeyEventHandler(OnModifierKeyChanged), handledEventsToo: true);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        // The cursor line moves by its margin, which raises nothing of its own; the caret is only set again when its place changed.
        LayoutUpdated += (_, _) => FollowCursorLine();
    }

    /// <summary>Windows message for the sideways wheel: a touchpad's two-finger swipe left or right (WPF has no event for it).</summary>
    private const int WmMouseHorizontalWheel = 0x020E;

    private const int WordBits = 16;
    private HwndSource? windowSource;

    /// <summary>The height of all the roll has around its ruler and notes: the tool bar, the sideways scroll bar and the status line.</summary>
    public double BarsHeight => ToolBar.DesiredSize.Height + SidewaysBar.DesiredSize.Height + RollStatusText.DesiredSize.Height;

    private void OnLoaded(object sender, RoutedEventArgs eventArgs)
    {
        windowSource = PresentationSource.FromVisual(this) as HwndSource;
        windowSource?.AddHook(OnWindowMessage);
    }

    private void OnUnloaded(object sender, RoutedEventArgs eventArgs)
    {
        windowSource?.RemoveHook(OnWindowMessage);
        windowSource = null;
    }

    /// <summary>
    /// A sideways wheel step over the roll scrolls it in time (FR-A16); the pinch of a touchpad already arrives as Ctrl+wheel, which zooms.
    /// A positive delta means right, the opposite of the Shift+wheel direction, so the delta is turned around.
    /// </summary>
    private IntPtr OnWindowMessage(IntPtr window, int message, IntPtr wordParameter, IntPtr longParameter, ref bool isHandled)
    {
        if (message != WmMouseHorizontalWheel || Model is not { } model || !Surface.IsMouseOver)
        {
            return IntPtr.Zero;
        }

        int delta = (short)((wordParameter.ToInt64() >> WordBits) & 0xFFFF);
        model.ScrollSideways(delta);
        isHandled = true;
        return IntPtr.Zero;
    }

    private PianoRollViewModel? Model => DataContext as PianoRollViewModel;

    /// <summary>
    /// The roll's own keys while it has the keyboard. During a drag: Esc and Ctrl+Z cancel it (BR-GE43, GE44) and Space plays while the drag goes on
    /// (BR-GE20). Else the rows of EditorKeys with the Roll scope win over the Editor's keys (BR-GE1, GE4), Ctrl+Plus and Ctrl+Minus zoom the roll in
    /// time (BR-GA42), Ctrl+Up, Ctrl+Down, Ctrl+A, Ctrl+C, Ctrl+X and Ctrl+V act on the roll's notes, the menu key opens the roll's menu, and the Editor's keys of <see cref="RollEditorKeys"/> work as in the score. False when the key is
    /// not one of these, so the Editor's other keys go on as before.
    /// </summary>
    public bool HandleKey(KeyEventArgs eventArgs)
    {
        if (Model is not { } model || FocusedControl.TakesKeysItself())
        {
            return false;
        }

        if (model.IsGestureActive)
        {
            return HandleKeyDuringDrag(eventArgs, model);
        }

        return HandleMenuKey(eventArgs, model) || HandlePianoKey(eventArgs, model) || HandleRollScopeKey(eventArgs, model) || HandleControlKey(eventArgs, model) || HandleEditorKey(eventArgs, model);
    }

    /// <summary>A list of the roll's tool bar closed: the keyboard goes back to the notes.</summary>
    private void OnRollChoiceClosed(object? sender, EventArgs eventArgs)
    {
        // A choice of the tuplet list is a finished text: it is taken before the keyboard leaves.
        if (sender == GridTupletBox)
        {
            TakeGridTuplet(sender);
        }

        if (sender is ComboBox { IsKeyboardFocusWithin: true })
        {
            Focus();
        }
    }

    /// <summary>Enter takes the typed ratio, then the keyboard goes back to the notes; an open list handles its own Enter.</summary>
    private void OnGridTupletKey(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key != Key.Enter || sender is not ComboBox { IsDropDownOpen: false } box)
        {
            return;
        }

        TakeGridTuplet(box);
        Focus();
        eventArgs.Handled = true;
    }

    private void OnGridTupletFocusChanged(object sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.NewValue is false)
        {
            TakeGridTuplet(sender);
        }
    }

    /// <summary>The finished text goes to the grid; the box then shows the tuplet that is really used (R15-S02-003).</summary>
    private void TakeGridTuplet(object? sender)
    {
        if (sender is not ComboBox box || Model is not { } model || box.GetBindingExpression(ComboBox.TextProperty) is not { } binding)
        {
            return;
        }

        if (box.Text != model.GridTupletText)
        {
            binding.UpdateSource();
        }

        binding.UpdateTarget();
    }

    /// <summary>The menu key or Shift+F10(Windows reports F10 as a system key): the roll's note menu for the selection, else its empty-space menu (BR-GE37).</summary>
    private static bool HandleMenuKey(KeyEventArgs eventArgs, PianoRollViewModel model)
    {
        var modifiers = Keyboard.Modifiers;
        string keyName = PressedKey.Of(eventArgs).ToString();
        var row = EditorKeys.Find(keyName, modifiers.HasFlag(ModifierKeys.Control), modifiers.HasFlag(ModifierKeys.Shift));
        return row?.Action == EditorAction.ContextMenu && model.OpenMenuByKey();
    }

    /// <summary>
    /// The MIDI keyboard's rest key enters a rest. With the computer keyboard as a piano, a plain key of its two octaves plays a note and wins over the roll's key of the same letter (FR-N01). The number pad is
    /// left out: its digits are the same key names as the number row.
    /// </summary>
    private static bool HandlePianoKey(KeyEventArgs eventArgs, PianoRollViewModel model)
    {
        if (Keyboard.Modifiers != ModifierKeys.None || eventArgs.Key is >= Key.NumPad0 and <= Key.NumPad9)
        {
            return false;
        }

        return model.PianoKeyDown(eventArgs.Key.ToString());
    }

    /// <summary>Snap and Delete of a line of the Off scale list make the list anew: the keyboard goes to the same button of the line at that place.</summary>
    private void OnOffScaleRowClick(object sender, RoutedEventArgs eventArgs)
    {
        if (sender is not Button { DataContext: { } line, Content: string kind })
        {
            return;
        }

        int place = OffScaleList.Items.IndexOf(line);
        // The command of the button runs after this; the list is laid out again before the keyboard moves.
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => RowFocus.AfterRemove(
            OffScaleList, place, button => Equals(button.Content, kind), LeaveOffScaleList));
    }

    private void LeaveOffScaleList()
    {
        OffScalePopup.IsOpen = false;
        Focus();
    }

    /// <summary>A row of the roll's scope: a plain key, or Shift with an arrow. A key held down repeats it (one undo step each, BR-GE42), except the tools.</summary>
    private static bool HandleRollScopeKey(KeyEventArgs eventArgs, PianoRollViewModel model)
    {
        var modifiers = Keyboard.Modifiers;
        if (modifiers is not (ModifierKeys.None or ModifierKeys.Shift))
        {
            return false;
        }

        var row = RollEditorKeys.RollRowOf(EditorKeys.All, PressedKey.Of(eventArgs).ToString(), modifiers == ModifierKeys.Shift, model.IsKeyboardPiano);
        if (row is not null && eventArgs.IsRepeat && EditorKeys.ActsOncePerPress(row.Action))
        {
            return true;
        }

        return row is not null && model.RunRollKey(row, PressedKey.Of(eventArgs).ToString());
    }

    /// <summary>Ctrl+Up and Ctrl+Down are the roll's own; zoom, Select all, Copy, Cut and Paste have the keys of the Editor's key list, so own keys work here too.</summary>
    private static bool HandleControlKey(KeyEventArgs eventArgs, PianoRollViewModel model)
    {
        var modifiers = Keyboard.Modifiers;
        if (modifiers == ModifierKeys.Control && eventArgs.Key is Key.Up or Key.Down)
        {
            return model.MoveByOctave(eventArgs.Key == Key.Up ? 1 : -1);
        }

        string keyName = PressedKey.Of(eventArgs).ToString();
        var action = RollEditorKeys.OwnActionOf(EditorKeys.All, keyName, modifiers.HasFlag(ModifierKeys.Control), modifiers.HasFlag(ModifierKeys.Shift), modifiers.HasFlag(ModifierKeys.Alt));
        switch (action)
        {
            case EditorAction.ZoomIn or EditorAction.ZoomOut:
                model.ZoomTime(action == EditorAction.ZoomIn);
                return true;
            case EditorAction.SelectAll:
                return model.SelectAllNotes();
            case EditorAction.Copy:
                return model.CopyNotes();
            case EditorAction.Cut:
                return model.CutNotes();
            case EditorAction.Paste:
                return model.PasteNotes(null);
            default:
                return false;
        }
    }

    private static bool HandleEditorKey(KeyEventArgs eventArgs, PianoRollViewModel model)
    {
        var modifiers = Keyboard.Modifiers;
        bool ctrl = modifiers.HasFlag(ModifierKeys.Control);
        bool shift = modifiers.HasFlag(ModifierKeys.Shift);
        bool alt = modifiers.HasFlag(ModifierKeys.Alt);
        // With Alt held Windows reports a system key: the key itself is in SystemKey.
        string keyName = PressedKey.Of(eventArgs).ToString();
        var row = EditorKeys.Find(keyName, ctrl, shift, alt: alt);
        if (row is null || !RollEditorKeys.PassesOn(row.Action))
        {
            return false;
        }

        // A held key of the once-per-press list is taken and not run again.
        return (eventArgs.IsRepeat && EditorKeys.ActsOncePerPress(row.Action)) || model.PressEditorKey(row.Action, keyName, ctrl, shift, alt);
    }

    private void OnModifierKeyChanged(object sender, KeyEventArgs eventArgs)
    {
        if (!eventArgs.IsRepeat && PressedKey.Of(eventArgs) is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt)
        {
            Model?.RepeatLastMove(CurrentModifiers());
        }
    }

    /// <summary>The key of a held tool went up (X: Erase is over and the tool before it is back).</summary>
    private void OnRollKeyUp(object sender, KeyEventArgs eventArgs)
    {
        // Not looked up in the key list: Shift is often let go first, and an own key with Shift would not be found without it.
        Model?.ReleaseHeldTool(PressedKey.Of(eventArgs).ToString());

        if (eventArgs.Key is not (>= Key.NumPad0 and <= Key.NumPad9))
        {
            Model?.PianoKeyUp(eventArgs.Key.ToString());
        }
    }

    /// <summary>A .mid file over the roll may be dropped on it (FR-N21); another file is left to the Editor, which opens it as a song.</summary>
    private void OnSurfaceDragOver(object sender, DragEventArgs eventArgs)
    {
        if (DroppedMidiPath(eventArgs) is null)
        {
            return;
        }

        eventArgs.Effects = DragDropEffects.Copy;
        eventArgs.Handled = true;
    }

    private void OnSurfaceDrop(object sender, DragEventArgs eventArgs)
    {
        if (DroppedMidiPath(eventArgs) is null || Model is not { } model || eventArgs.Data.GetData(DataFormats.FileDrop) is not string[] paths)
        {
            return;
        }

        var (first, sentence) = DroppedFiles.Take(paths);
        var point = eventArgs.GetPosition(Surface);
        // The place is taken now, while the mouse is still there; a file the roll does not take is left to the Editor.
        if (model.MidiDropTick(first, point.X, point.Y) is not { } tick)
        {
            return;
        }

        eventArgs.Handled = true;
        AfterDrop.Run(this, () => Focus(), () => model.AddDroppedMidi(first, tick, sentence));
    }

    private static string? DroppedMidiPath(DragEventArgs eventArgs) =>
        eventArgs.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths && RollMidiImport.HasMidiEnding(paths[0]) ? paths[0] : null;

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

        // No other command runs until the button is let go.
        return EditorKeys.IsHeldBackByADrag(eventArgs.Key.ToString(), modifiers.HasFlag(ModifierKeys.Alt));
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

    private void OnSurfaceSizeChanged(object sender, SizeChangedEventArgs eventArgs) => SendSize();

    /// <summary>
    /// An eye was switched by a click or through UI Automation (which gives no click). It then reads the track's value again: the button flips
    /// itself, and the active track always stays shown.
    /// </summary>
    private void OnTrackEyeToggled(object sender, RoutedEventArgs eventArgs)
    {
        if (sender is not ToggleButton { DataContext: RollTrackItem item } eye || eye.IsChecked == item.IsShown)
        {
            return;
        }

        Model?.ToggleTrackEyeCommand.Execute(item);
        eye.GetBindingExpression(ToggleButton.IsCheckedProperty)?.UpdateTarget();
    }

    private void SendSize() => Model?.SetSize(Surface.ActualWidth, Surface.ActualHeight, VisualTreeHelper.GetDpi(this).DpiScaleX);

    /// <summary>The window went to a screen with another scaling: the picture is made again for it, also when the size stays.</summary>
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        SendSize();
    }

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

    private readonly PressedSpot surfacePress = new();

    private (double X, double Y) SurfacePlace()
    {
        Point corner = Surface.TranslatePoint(default, Window.GetWindow(this));
        return (corner.X, corner.Y);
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

        var (x, y) = surfacePress.Press((point.X, point.Y), SurfacePlace(), isRepeat: eventArgs.ClickCount > 1);
        bool isActive = model.MouseDown(x, y, button, CurrentModifiers(), eventArgs.ClickCount);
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

        var (x, y) = surfacePress.At((point.X, point.Y));
        model.MouseMove(x, y, CurrentModifiers());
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
        var (x, y) = surfacePress.At((point.X, point.Y));
        surfacePress.Release();
        model.MouseUp(x, y, button, CurrentModifiers());
        if (!model.IsGestureActive)
        {
            Surface.ReleaseMouseCapture();
        }

        eventArgs.Handled = true;
    }

    /// <summary>The mouse was taken away (Alt+Tab, a window on top): the drag is cancelled and nothing is done (BR-GL49).</summary>
    private void OnSurfaceLostCapture(object sender, MouseEventArgs eventArgs)
    {
        surfacePress.Release();
        Model?.CancelGesture();
        Model?.EndPan();
    }

    /// <summary>The keyboard left the roll during a drag (Alt+Tab): the drag is cancelled (BR-GL49).</summary>
    private void OnKeyboardFocusWithinChanged(object sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        FollowCursorLine();
        if (Model is { } rollModel)
        {
            rollModel.HasKeyboard = IsKeyboardFocusWithin;
        }

        if (!IsKeyboardFocusWithin)
        {
            Model?.ReleaseHeldTool();
            Model?.ReleaseKeyboard();
        }

        if (!IsKeyboardFocusWithin && Model is { IsGestureActive: true } model)
        {
            model.CancelGesture();
            Surface.ReleaseMouseCapture();
        }
    }

    /// <summary>The Windows caret stands on the cursor line while the roll has the keyboard (the Magnifier follows it).</summary>
    private void FollowCursorLine()
    {
        double scale = VisualTreeHelper.GetDpi(CursorLine).DpiScaleX;
        var margin = CursorLine.Margin;
        SpotBox? line = CursorLine.IsVisible
            ? new SpotBox(margin.Left * scale, margin.Top * scale, CursorLine.ActualWidth * scale, CursorLine.ActualHeight * scale)
            : null;
        SystemCaret.Follow(Surface, line, IsKeyboardFocusWithin);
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
        var hold = Model?.TakeMenuHold();
        if (lines.Count == 0)
        {
            hold?.Dispose();
            return;
        }

        var menu = new ContextMenu { Style = (Style)FindResource("IconContextMenu"), PlacementTarget = Surface, Placement = PlacementMode.MousePoint };
        if (Model?.MenuAnchor is { } anchor)
        {
            menu.Placement = PlacementMode.Relative;
            menu.HorizontalOffset = anchor.X;
            menu.VerticalOffset = anchor.Y;
        }

        lines.ToList().ForEach(line => menu.Items.Add(MenuItemOf(line)));
        // Windows closes the menu before it raises the line's Click, so the hold is given back afterwards, not in Closed itself.
        menu.Closed += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Background, () => hold?.Dispose());
        menu.IsOpen = true;
    }

    private MenuItem MenuItemOf(RollMenuLine line)
    {
        var item = new MenuItem { Header = line.Label, InputGestureText = line.Shortcut, IsChecked = line.IsChecked == true, IsEnabled = line.IsEnabled, Style = (Style)FindResource("IconMenuItem") };
        // Only a line that can be on or off says so to a screen reader.
        if (line.IsChecked is { } isOn)
        {
            System.Windows.Automation.AutomationProperties.SetItemStatus(item, MenuTicks.StatusOf(isOn));
        }

        if (line.Children is null)
        {
            item.Click += (sender, eventArgs) => Model?.RunMenuLine(line);
            return item;
        }

        line.Children.ToList().ForEach(child => item.Items.Add(MenuItemOf(child)));
        return item;
    }
}
