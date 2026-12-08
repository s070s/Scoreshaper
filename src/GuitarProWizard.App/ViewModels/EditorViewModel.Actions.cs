using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App.ViewModels;

/// <summary>The keys the window runs itself (EditorKeys.IsRunByWindow): files, bars, spelling, views and checking. Each one does what its button or menu line does.</summary>
public sealed partial class EditorViewModel
{
    /// <summary>Runs the action of a key of the window. Nothing happens when its button would be off (no song, the Demo) or no song is open.</summary>
    public void RunWindowAction(EditorAction action)
    {
        switch (action)
        {
            case EditorAction.NewSong:
                NewSong();
                return;
            case EditorAction.ToggleFiles:
                IsFilesPanelShown = !IsFilesPanelShown;
                return;
        }

        if (screen is null)
        {
            return;
        }

        switch (action)
        {
            case EditorAction.SaveAs:
                RunIfEnabled(SaveAsCommand);
                break;
            case EditorAction.SaveCopy:
                RunIfEnabled(SaveCopyCommand);
                break;
            case EditorAction.CloseSong:
                CloseSong();
                break;
            case EditorAction.DeleteSong:
                RunIfEnabled(DeleteSongCommand);
                break;
            case EditorAction.ShowInFolder:
                RunIfEnabled(ShowSongInFolderCommand);
                break;
            case EditorAction.ZoomIn:
                ChangeZoom(1);
                break;
            case EditorAction.ZoomOut:
                ChangeZoom(-1);
                break;
            case EditorAction.ToggleLayout:
                IsPageLayout = !IsPageLayout;
                break;
            case EditorAction.ToggleDetails:
                IsSidePanelShown = !IsSidePanelShown;
                break;
            case EditorAction.Follow:
                FollowPlay();
                break;
            case EditorAction.PreviousToCheck:
                PreviousToCheck();
                break;
            case EditorAction.KeepUnsure:
                KeepUnsure();
                break;
            case EditorAction.DeleteUnsure:
                DeleteUnsure();
                break;
            case EditorAction.AcceptAllUnsure:
                AcceptAllUnsure();
                break;
            default:
                RunMenuLine(action);
                break;
        }
    }

    /// <summary>The bar and spelling keys do what the line of the right-click menu does (EditorMenu.EntryFor).</summary>
    private void RunMenuLine(EditorAction action)
    {
        if (menu?.EntryFor(action) is { } entry)
        {
            RunMenu(entry);
        }
    }

    private static void RunIfEnabled(IRelayCommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    /// <summary>The Insert button: the same switch as the Insert key.</summary>
    private void ToggleInsertMode()
    {
        if (screen is null)
        {
            return;
        }

        screen.Entry.IsInsertMode = !screen.Entry.IsInsertMode;
        RefreshToolbar();
    }
}
