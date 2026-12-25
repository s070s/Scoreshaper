using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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

        // Alt combinations arrive as Key.System; the key itself is in SystemKey.
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;
        viewModel.EditorKeyList.Press(key.ToString(), modifiers.HasFlag(ModifierKeys.Control), modifiers.HasFlag(ModifierKeys.Shift), modifiers.HasFlag(ModifierKeys.Alt));
        e.Handled = true;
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
