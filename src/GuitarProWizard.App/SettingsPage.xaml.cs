using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using GuitarProWizard.App.ViewModels;

namespace GuitarProWizard.App;

/// <summary>The All settings page: a navigation list and the settings cards of the chosen page (see SettingsPage.xaml).</summary>
public partial class SettingsPage : UserControl
{
    public SettingsPage()
    {
        InitializeComponent();
    }

    /// <summary>While a Change of the Editor keys page waits for its key, the next key pressed goes to the page's list (Esc cancels), not to the control that has the keyboard.</summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (DataContext is not MainViewModel { EditorKeyList.IsChanging: true } viewModel)
        {
            return;
        }

        Key key = PressedKey.Of(e);
        var modifiers = Keyboard.Modifiers;
        viewModel.EditorKeyList.Press(key.ToString(), modifiers.HasFlag(ModifierKeys.Control), modifiers.HasFlag(ModifierKeys.Shift), modifiers.HasFlag(ModifierKeys.Alt));
        e.Handled = true;
    }

    /// <summary>Delete of a track change removes its row and the button with it: the keyboard goes on in the list.</summary>
    private void OnDeleteChangeClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: { } row })
        {
            return;
        }

        int removed = TrackChangesList.Items.IndexOf(row);
        // The command of the button runs after this; the list is laid out again before the keyboard moves.
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => RowFocus.AfterRemove(
            TrackChangesList, removed, button => button.Tag is "Delete", () => AddTrackChangeButton.Focus()));
    }

    /// <summary>A songs folder typed into the box counts as chosen when the box is left.</summary>
    private void OnSongsFolderBoxLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            _ = viewModel.FollowMovedSongs();
        }
    }

    /// <summary>The Change button lost the keyboard (a click or Tab elsewhere): the page stops waiting for a key.</summary>
    private void OnChangeButtonLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.EditorKeyList.CancelChange();
        }
    }
}
