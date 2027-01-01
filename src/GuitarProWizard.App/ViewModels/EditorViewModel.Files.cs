using System.IO;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>Rename, Delete and Show in folder (ED-FILES) for a song of the files panel and for the open song ('...' menu, F2). EditorFileActions has the questions and the logic.</summary>
public sealed partial class EditorViewModel
{
    /// <summary>The song open in the Editor has a file (a new song has none yet).</summary>
    public bool HasOpenFile => openSong is { FilePath.Length: > 0 };

    /// <summary>Rename and Delete are off in the Demo (BR-003).</summary>
    public bool CanChangeOpenFile => HasOpenFile && !ProductInfo.IsDemo;

    /// <summary>Rename and Delete of a song of the files panel; the Demo has neither.</summary>
    public static bool CanChangeFiles => !ProductInfo.IsDemo;

    /// <summary>The Rename and Delete lines and icons of a row are grey while a song is read, too.</summary>
    public bool CanChangeFilesNow => CanChangeFiles && !IsOpening;

    [RelayCommand(CanExecute = nameof(CanChangeOpenFile))]
    private void RenameSong() => RenameFile(openSong!.FilePath);

    [RelayCommand(CanExecute = nameof(CanChangeOpenFile))]
    private void DeleteSong() => DeleteFile(openSong!.FilePath);

    [RelayCommand(CanExecute = nameof(HasOpenFile))]
    private void ShowSongInFolder() => ShowInFolder(openSong!.FilePath);

    /// <summary>F2: renames the open song.</summary>
    public void RenameOpenSong()
    {
        if (CanChangeOpenFile)
        {
            RenameFile(openSong!.FilePath);
        }
    }

    public void RenameFile(string path) => ChangeFile(path, actions => actions.Rename(path, () => OpenFilePath));

    public void DeleteFile(string path) => ChangeFile(path, actions => actions.Delete(path, () => OpenFilePath));

    /// <summary>Opens Explorer with the song selected.</summary>
    public void ShowInFolder(string path)
    {
        string problem = File.Exists(path) ? Dialogs.ShowFileInFolder(path) : SongFiles.MissingFileMessage;
        if (problem.Length > 0)
        {
            ShowSaveNotice(problem, NoticeKind.Error);
        }
    }

    private string OpenFilePath => openSong?.FilePath ?? "";

    private void RefreshFileCommands()
    {
        OnPropertyChanged(nameof(HasOpenFile));
        OnPropertyChanged(nameof(CanChangeOpenFile));
        RenameSongCommand.NotifyCanExecuteChanged();
        DeleteSongCommand.NotifyCanExecuteChanged();
        ShowSongInFolderCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// The open song was renamed: only its path and place change, as after Save as. The music, the cursor, the Undo list and the view stay; the backup copies the rename
    /// removed (they were named after the old path) are made again under the new name when the song has unsaved changes.
    /// </summary>
    private void MoveOpenSongTo(string newPath)
    {
        var (songsFolder, saveFolder) = folders();
        openSong = SongSaver.MovedTo(openSong!, newPath, FolderPaths.Clean(songsFolder), FolderPaths.Clean(saveFolder));
        FileLocation = PlaceName(openSong.Place);
        SongTitle = TitleOf(openSong);
        changedSinceBackup = screen?.History.IsModified ?? false;
        // A copy still being made under the old name is thrown away; the next one takes the new name.
        backupRound++;
        RefreshFileCommands();
    }

    /// <summary>Asks and does the change; the Recent and Pinned lists follow it, and the open song is closed (deleted), kept under its new name (renamed) or opened again (replaced).</summary>
    private void ChangeFile(string path, Func<EditorFileActions, FileOutcome> change)
    {
        // The song being read may be the one to change, or take the open song's place under the question.
        if (IsOpening)
        {
            ShowSaveNotice("Wait until the song is open.", NoticeKind.Info);
            return;
        }

        // Asked before the change: the song's row and its neighbours are still there.
        var choiceAfter = Files.PlaceOf(path);
        var outcome = change(new EditorFileActions(new WindowQuestions(OpenSongHasChanges), backups: backups));
        if (outcome.Kind == FileOutcomeKind.Unchanged)
        {
            return;
        }

        if (outcome.Kind == FileOutcomeKind.Failed)
        {
            ShowSaveNotice(outcome.Message, NoticeKind.Error);
            return;
        }

        EditorFileActions.UpdateLists(editorSettings(), path, outcome);
        saveSettings();
        if (outcome.OpenSongRenamed)
        {
            MoveOpenSongTo(outcome.NewPath);
        }
        else if (outcome.OpenSongAffected)
        {
            CloseWithoutAsking();
            if (outcome.Kind == FileOutcomeKind.Renamed)
            {
                var (songsFolder, saveFolder) = folders();
                Show(EditorSongs.Open(outcome.NewPath, FolderPaths.Clean(songsFolder), FolderPaths.Clean(saveFolder)));
            }
        }

        Files.ShowRecent();
        _ = Files.RefreshAsync(choiceAfter(outcome.NewPath));
        ShowSaveNotice(outcome.Message, NoticeKind.Success);
    }

    /// <summary>Whether the open song has changes that are not saved; a running take and a value still being typed are taken into it first.</summary>
    private bool OpenSongHasChanges()
    {
        PianoRoll.FinishRecordingNow();
        FinishScoreTakeNow();
        return SongReadyToWrite() is not null && toolbar?.HasUnsavedChanges == true;
    }

    /// <summary>The questions of EditorFileActions as the app's dialogs.</summary>
    private sealed class WindowQuestions(Func<bool> openSongHasChanges) : IFileQuestions
    {
        public string? AskName(string question, string currentName, Func<string, string> check) => Dialogs.AskName(question, currentName, check);

        // Both a replace and a delete remove a file, so the button is the red one.
        public bool Confirm(string question, string actionText) => Dialogs.Ask(question, actionText, removesFiles: true);

        public bool OpenSongHasChanges() => openSongHasChanges();
    }
}
