using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>The Export window (File menu): Guitar Pro, MIDI, PDF and PNG files of the song's parts (EditorExport does the work).</summary>
public sealed partial class EditorViewModel
{
    /// <summary>The folder of the last export, shown as an "Open folder" button next to the notice; "" when the notice has none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSaveNoticeFolder))]
    private string saveNoticeFolder = "";

    public bool HasSaveNoticeFolder => SaveNoticeFolder.Length > 0;

    [RelayCommand]
    private void OpenSaveNoticeFolder()
    {
        string folder = SaveNoticeFolder;
        string problem = Dialogs.OpenFolder(folder, "the export folder");
        if (problem.Length > 0)
        {
            ShowSaveNotice(problem, NoticeKind.Error);
        }
    }

    private void OpenExport()
    {
        if (screen is not { } current || !CanSave)
        {
            return;
        }

        string songName = openSong is { FilePath.Length: > 0 } file ? Path.GetFileNameWithoutExtension(file.FilePath) : SongTitle;
        var sheet = new SheetSettings().WithConcertPitch(editorSettings().ConcertPitch);
        var saver = new SongSaver();
        var items = current.Selection.Items.ToList();
        var asked = Dialogs.AskExport(current.Score, songName, ExportFolder(), items.Count > 0, request =>
        {
            // The Guitar Pro save rounds the notes for a moment; a sound being written on a pool thread starts again (as in a save).
            current.History.ReadGate.MarkTouched();
            return EditorExport.Run(current.Score, items, request, sheet, saver);
        });
        if (asked is not var (result, folder) || result.Files.Count == 0)
        {
            return;
        }

        string line = EditorExport.DoneLine(result.Files);
        ShowSaveNotice(result.Warning.Length > 0 ? $"{line} {result.Warning}" : line, result.Warning.Length > 0 ? NoticeKind.Warning : NoticeKind.Success);
        SaveNoticeFolder = folder;
    }
}
