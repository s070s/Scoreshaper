using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The right-click menu of a result row (Play and Copy as MIDI have their own files): Open in the Editor, Show in folder,
/// Open with your default program, and the drag hint line and tip.
/// </summary>
public sealed partial class MainViewModel
{
    private const string FileGoneText = "Nothing was opened: the file of this part is not there any more.";
    private const string SongGoneText = "Nothing was opened: the original song file is not there any more.";

    // ----- The menu items that need a file -----

    /// <summary>The part rows under the chosen song row (none for a part row).</summary>
    private List<PartFiles> PartsOfSelectedSong() => SelectedResult is { IsSongRow: true } song
        ? Results.Where(part => !part.IsSongRow && part.File == song.File).Select(part => new PartFiles(part.FileState, part.OutputPaths)).ToList()
        : [];

    /// <summary>True when the two Open lines mean the original song: a song row without exactly one written part.</summary>
    private bool OpensOriginalSong() => SelectedResult is { IsSongRow: true } && !ResultRowActions.SongRowOpensItsPart(PartsOfSelectedSong());

    public string OpenInEditorText => ResultRowActions.EditorMenuText(PartsOfSelectedSong().Count);

    public string OpenWithDefaultText => ResultRowActions.DefaultProgramMenuText(PartsOfSelectedSong().Count);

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

    private bool SelectedRowCanOpen()
    {
        if (SelectedResult is not { IsSongRow: true } song)
        {
            return SelectedRowHasFile();
        }

        return ResultRowActions.CanOpenSongRow(PartsOfSelectedSong(), song.SourcePath);
    }

    /// <summary>The menu items are greyed or lit again when another row is chosen.</summary>
    private void RefreshRowMenu()
    {
        OpenInEditorCommand.NotifyCanExecuteChanged();
        ShowInFolderCommand.NotifyCanExecuteChanged();
        OpenWithDefaultProgramCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(OpenInEditorText));
        OnPropertyChanged(nameof(OpenWithDefaultText));
    }

    /// <summary>
    /// The path of the chosen row's file, or "" after a notice that says why there is none. With wholeSong a song row without
    /// exactly one written part gives the original song file; a part, and Show in folder, use the part's output.
    /// </summary>
    private string FileOfSelectedRow(bool wholeSong = false)
    {
        bool opensOriginal = wholeSong && OpensOriginalSong();
        string? path = opensOriginal
            ? ResultRowActions.SongFile(SelectedResult!.SourcePath)
            : ResultRowActions.TargetFile(OutputsOfSelectedRow());
        if (path == null)
        {
            ShowDragNotice(opensOriginal ? SongGoneText : FileGoneText);
            return "";
        }

        ShowDragNotice("");
        return path;
    }

    /// <summary>Enter and "Open in the Editor": the Editor area opens with this part, or with the original song for a song row (unsaved changes there ask first).</summary>
    [RelayCommand(CanExecute = nameof(SelectedRowCanOpen))]
    private void OpenInEditor()
    {
        // Read before opening: the Editor area may change the chosen row. A song row opens the original song, which is no part.
        bool opensPart = !OpensOriginalSong();
        string path = FileOfSelectedRow(wholeSong: true);
        if (path.Length > 0)
        {
            OpenSongInEditorArea(path, opensPart ? () => MarkStarted(GetStartedStep.OpenInEditor) : null);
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

    [RelayCommand(CanExecute = nameof(SelectedRowCanOpen))]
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
