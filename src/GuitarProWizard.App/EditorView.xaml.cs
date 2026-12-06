using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using GuitarProWizard.App.ViewModels;

namespace GuitarProWizard.App;

/// <summary>The Editor area of the window (see EditorView.xaml): passes the music area's size, wheel, clicks, drags and keys to the view model.</summary>
public partial class EditorView : UserControl
{
    private const int WheelNotch = 120;

    private int wheelRemainder;

    public EditorView()
    {
        InitializeComponent();
        Loaded += (_, _) => SendSize();
        IsVisibleChanged += OnVisibleChanged;
        PreviewKeyDown += OnEditorKeyDown;
    }

    private EditorViewModel? Model => MusicArea.DataContext as EditorViewModel;

    /// <summary>The folders may have changed since the Editor was last shown (a run, a save), so the files panel looks again.</summary>
    private async void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs eventArgs)
    {
        if (IsVisible && Model is { } model)
        {
            await model.Files.RefreshAsync();
        }
    }

    private void OnSongDragOver(object sender, DragEventArgs eventArgs)
    {
        eventArgs.Effects = eventArgs.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        eventArgs.Handled = true;
    }

    private void OnSongDrop(object sender, DragEventArgs eventArgs)
    {
        if (eventArgs.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths)
        {
            Model?.OpenDropped(paths[0]);
        }

        eventArgs.Handled = true;
    }

    private void OnSongTreeDoubleClick(object sender, MouseButtonEventArgs eventArgs)
    {
        if ((eventArgs.OriginalSource as FrameworkElement)?.DataContext is SongEntry song)
        {
            Model?.Files.Open(song);
            eventArgs.Handled = true;
        }
    }

    private void OnSongTreeKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == Key.Enter && SongTree.SelectedItem is SongEntry song)
        {
            Model?.Files.Open(song);
            eventArgs.Handled = true;
        }
    }

    private void OnOpenSongClick(object sender, RoutedEventArgs eventArgs)
    {
        if ((sender as FrameworkElement)?.DataContext is SongEntry song)
        {
            Model?.Files.Open(song);
        }
    }

    private void OnPinSongClick(object sender, RoutedEventArgs eventArgs)
    {
        if ((sender as FrameworkElement)?.DataContext is SongEntry song)
        {
            Model?.Files.TogglePin(song);
        }
    }

    private void OnMoreClick(object sender, RoutedEventArgs eventArgs)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.PlacementTarget = button;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }

    private void OnCloseSongClick(object sender, RoutedEventArgs eventArgs) => Model?.CloseSongCommand.Execute(null);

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

    /// <summary>A click places the cursor; Ctrl adds to the selection; Alt and a drag draws a selection box (a plain drag selects a range).</summary>
    private void OnMusicClick(object sender, MouseButtonEventArgs eventArgs)
    {
        MusicArea.Focus();
        MusicArea.CaptureMouse();
        var (x, y) = PixelsOf(eventArgs);
        Model?.ClickAt(x, y, Keyboard.Modifiers.HasFlag(ModifierKeys.Control), Keyboard.Modifiers.HasFlag(ModifierKeys.Alt));
    }

    private void OnMusicMove(object sender, MouseEventArgs eventArgs)
    {
        var (x, y) = PixelsOf(eventArgs);
        if (MusicArea.IsMouseCaptured)
        {
            Model?.DragTo(x, y);
            return;
        }

        Model?.HoverAt(x, y);
        string tip = Model?.TipAt(x, y) ?? "";
        MusicArea.ToolTip = tip.Length == 0 ? null : tip;
    }

    private void OnMusicLeave(object sender, MouseEventArgs eventArgs) => Model?.HoverEnd();

    private void OnMusicRelease(object sender, MouseButtonEventArgs eventArgs)
    {
        MusicArea.ReleaseMouseCapture();
        Model?.ReleaseClick();
    }

    private (double X, double Y) PixelsOf(MouseEventArgs eventArgs)
    {
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Point point = eventArgs.GetPosition(MusicArea);
        return (point.X * scale, point.Y * scale);
    }

    /// <summary>The keys of the Editor (EditorKeys is the list). A key with Alt is left to the menus of Windows.</summary>
    private void OnMusicKeyDown(object sender, KeyEventArgs eventArgs)
    {
        var modifiers = Keyboard.Modifiers;
        if (modifiers.HasFlag(ModifierKeys.Alt))
        {
            return;
        }

        if (Model?.PressKey(eventArgs.Key.ToString(), modifiers.HasFlag(ModifierKeys.Control), modifiers.HasFlag(ModifierKeys.Shift)) == true)
        {
            eventArgs.Handled = true;
        }
    }

    /// <summary>F6 and Shift+F6 move between the files panel, the toolbar and the music, so the keyboard reaches every part (Tab inside the music switches tab and staff).</summary>
    private void OnEditorKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key != Key.F6)
        {
            return;
        }

        (UIElement[] Inside, Control Target)[] areas = [([FilesPanel], SongSearchBox), ([ToolbarFile, ToolbarOptions], OpenSongButton), ([MusicArea], MusicArea)];
        int current = Array.FindIndex(areas, area => area.Inside.Any(part => part.IsKeyboardFocusWithin));
        int step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1;
        areas[(current + step + areas.Length) % areas.Length].Target.Focus();
        eventArgs.Handled = true;
    }
}
