using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The right-click menu of a result row (Play and Copy as MIDI have their own files): Open in the editor, Show in folder,
/// Open with your default program, and the drag hint line and tip.
/// </summary>
public sealed partial class MainViewModel
{
    private const string FileGoneText = "Nothing was opened: the file of this part is not there any more.";
    private const string SongGoneText = "Nothing was opened: the original song file is not there any more.";

    // ----- The menu items that need a file -----

    /// <summary>The files of the chosen row: a song row stands for the files of all its parts.</summary>
    private IReadOnlyList<string> OutputsOfSelectedRow()
    {
        ResultRow? row = SelectedResult;
        if (row == null)
        {
            return [];
        }

        if (!row.HasParts)
        {
            return row.OutputPaths;
        }

        return Results.Where(part => !part.IsSongRow && part.File == row.File).SelectMany(part => part.OutputPaths).ToList();
    }

    private bool SelectedRowHasFile() => SelectedResult != null && ResultRowActions.HasFile(SelectedResult.FileState, OutputsOfSelectedRow());

    /// <summary>The menu items are greyed or lit again when another row is chosen.</summary>
    private void RefreshRowMenu()
    {
        OpenInEditorCommand.NotifyCanExecuteChanged();
        ShowInFolderCommand.NotifyCanExecuteChanged();
        OpenWithDefaultProgramCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// The path of the chosen row's file, or "" after a notice that says why there is none. With wholeSong a song row gives
    /// the original song file (like its drag does); a part, and Show in folder, use the part's output.
    /// </summary>
    private string FileOfSelectedRow(bool wholeSong = false)
    {
        bool isSongRow = SelectedResult is { HasParts: true };
        string? path = wholeSong && isSongRow
            ? ResultRowActions.SongFile(SelectedResult!.SourcePath)
            : ResultRowActions.TargetFile(OutputsOfSelectedRow());
        if (path == null)
        {
            ShowDragNotice(wholeSong && isSongRow ? SongGoneText : FileGoneText);
            return "";
        }

        ShowDragNotice("");
        return path;
    }

    /// <summary>Enter and "Open in the editor": the Editor area opens with this part, or with the original song for a song row (unsaved changes there ask first).</summary>
    [RelayCommand(CanExecute = nameof(SelectedRowHasFile))]
    private void OpenInEditor()
    {
        string path = FileOfSelectedRow(wholeSong: true);
        if (path.Length > 0)
        {
            OpenSongInEditorArea(path);
            MarkStarted(GetStartedStep.OpenInEditor);
        }
    }

    [RelayCommand(CanExecute = nameof(SelectedRowHasFile))]
    private void ShowInFolder()
    {
        string path = FileOfSelectedRow();
        if (path.Length > 0)
        {
            ShowDragNotice(Dialogs.ShowFileInFolder(path));
        }
    }

    [RelayCommand(CanExecute = nameof(SelectedRowHasFile))]
    private void OpenWithDefaultProgram()
    {
        string path = FileOfSelectedRow(wholeSong: true);
        if (path.Length > 0)
        {
            ShowDragNotice(HelpTexts.OpenWithWindows(path));
        }
    }

    // ----- The drag hint line and the teaching tip -----

    /// <summary>True once a run has finished with parts that can be dragged.</summary>
    private bool hasDraggableResults;

    /// <summary>The line above the table, until the musician has dragged once.</summary>
    public bool ShowDragHint => DragHints.ShowHintLine(Settings.CurrentSettings);

    /// <summary>"New: drag parts out", once after the first finished run.</summary>
    public bool ShowDragTip => DragHints.ShowTip(Settings.CurrentSettings, hasDraggableResults);

    /// <summary>A new table has no finished run yet (the tip waits for the run to end); a run that has ended with draggable parts lights the tip.</summary>
    private void RefreshDragHints(bool runFinished)
    {
        hasDraggableResults = runFinished && Results.Any(row => row.CanDrag);
        OnPropertyChanged(nameof(ShowDragHint));
        OnPropertyChanged(nameof(ShowDragTip));
    }

    [RelayCommand]
    private void DismissDragTip()
    {
        Settings.CurrentSettings.MarkTipSeen(DragHints.TipName);
        OnPropertyChanged(nameof(ShowDragTip));
        SaveLastSettings();
    }

    /// <summary>The window tells that a drag out of the table was dropped: the hint line and the tip are not needed any more.</summary>
    public void MarkPartsDragged()
    {
        MarkStarted(GetStartedStep.DragPart);
        if (!ShowDragHint)
        {
            return;
        }

        Settings.CurrentSettings.MarkTipSeen(DragHints.DraggedOnceName);
        RefreshDragHints(hasDraggableResults);
        SaveLastSettings();
    }
}
