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

    /// <summary>File, Export as text tab…: the track under the cursor as a .txt file (EditorTextTab does the work).</summary>
    private void ExportTextTab()
    {
        if (screen is not { } current || !CanSave)
        {
            return;
        }

        int track = current.Cursor.Track;
        string problem = EditorTextTab.Make(current.Score, track, ProductInfo.IsDemo).Problem;
        if (problem.Length > 0)
        {
            ShowSaveNotice(problem, NoticeKind.Error);
            return;
        }

        string songName = openSong is { FilePath.Length: > 0 } file ? Path.GetFileNameWithoutExtension(file.FilePath) : SongTitle;
        string? path = Dialogs.PickTextTabSavePath(EditorTextTab.SuggestedName(songName, current.Score.Tracks[track]), ExportFolder());
        if (path is null)
        {
            return;
        }

        var result = EditorTextTab.SaveTo(current.Score, track, path, ProductInfo.IsDemo);
        if (result.Problem.Length > 0)
        {
            ShowSaveNotice(result.Problem, NoticeKind.Error);
            return;
        }

        ShowSaveNotice(EditorExport.DoneLine(result.Files), NoticeKind.Success);
        SaveNoticeFolder = Path.GetDirectoryName(path) ?? "";
    }

    /// <summary>File, Export as MusicXML…: the whole song as a .musicxml or .mxl file (EditorMusicXml does the work); what the file leaves out comes as a warning.</summary>
    private void ExportMusicXml()
    {
        if (screen is not { } current || !CanSave)
        {
            return;
        }

        string problem = EditorMusicXml.Check(ProductInfo.IsDemo);
        if (problem.Length > 0)
        {
            ShowSaveNotice(problem, NoticeKind.Error);
            return;
        }

        string songName = openSong is { FilePath.Length: > 0 } file ? Path.GetFileNameWithoutExtension(file.FilePath) : SongTitle;
        string? path = Dialogs.PickMusicXmlSavePath(EditorMusicXml.SuggestedName(songName), ExportFolder());
        if (path is null)
        {
            return;
        }

        var result = EditorMusicXml.SaveTo(current.Score, path, ProductInfo.IsDemo);
        if (result.Problem.Length > 0)
        {
            ShowSaveNotice(result.Problem, NoticeKind.Error);
            return;
        }

        string line = EditorExport.DoneLine(result.Files);
        ShowSaveNotice(result.Warning.Length > 0 ? $"{line} {result.Warning}" : line, result.Warning.Length > 0 ? NoticeKind.Warning : NoticeKind.Success);
        SaveNoticeFolder = Path.GetDirectoryName(path) ?? "";
    }

    /// <summary>File, Save as template…: asks a name and keeps the tracks of the open song (no music) as a template of New song's Start from list (TemplateStore does the work).</summary>
    private void SaveAsTemplate()
    {
        if (screen is not { } current || !CanSave)
        {
            return;
        }

        string? name = Dialogs.AskName("Save as template?\n\nType a name. The template keeps the tracks of this song with their sounds and tunings, not the music, and is listed under Start from in New song.",
            "", TemplateStore.NameProblem, "Save");
        if (name is null)
        {
            return;
        }

        string problem = templateStore.Save(name, current.Score);
        ShowSaveNotice(problem.Length > 0 ? problem : $"Saved the template {name}. It is listed under Start from in New song.", problem.Length > 0 ? NoticeKind.Error : NoticeKind.Success);
    }

    /// <summary>File, Copy as text tab: the same text, on the clipboard.</summary>
    private void CopyTextTab()
    {
        if (screen is not { } current || !CanSave)
        {
            return;
        }

        var (problem, text) = EditorTextTab.Make(current.Score, current.Cursor.Track, ProductInfo.IsDemo);
        if (problem.Length == 0 && !Dialogs.PutOnClipboard(text))
        {
            problem = "Could not copy because another program is using the clipboard. Try again.";
        }

        ShowSaveNotice(problem.Length > 0 ? problem : EditorTextTab.CopiedLine, problem.Length > 0 ? NoticeKind.Error : NoticeKind.Success);
    }
}
