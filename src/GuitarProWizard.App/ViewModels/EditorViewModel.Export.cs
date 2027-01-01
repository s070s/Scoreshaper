using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.App.Sound;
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

    /// <summary>What a run reads in the songs folder, for the line that says an export lands among the songs.</summary>
    public Func<InputSettings> SongsFolderInput { get; set; } = () => new InputSettings();

    private void OpenExport()
    {
        if (!CanSave || SongReadyToWrite() is not { } current)
        {
            return;
        }

        string songName = EditorAudioExport.ExportName(openSong?.FilePath ?? "", SongTitle);
        var sheet = sheetSettings().ForEditor(editorSettings());
        var saver = new SongSaver();
        var items = current.Selection.Items.ToList();
        var onScreen = PartTicks.PartOnScreen(current.Score, current.ShownTracks);
        var asked = WithTheSongAtRest(() => Dialogs.AskExport(current.Score, songName, ExportFolder(), items.Count > 0, onScreen, PartTicks.HiddenTracksLine(current.Score, current.ShownTracks), (request, show, cancel) =>
        {
            // The Guitar Pro save rounds the notes for a moment; a sound being written on a pool thread starts again (as in a save).
            current.History.ReadGate.MarkTouched();
            return current.History.ReadGate.Read(() =>
                EditorExport.Run(current.Score, items, request, sheet, saver, current.Review?.Check, show, cancel: cancel));
        }, (format, target) => EditorExport.SongsFolderLine(format, target, folders(), SongsFolderInput())));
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
        if (!CanSave || SongReadyToWrite() is not { } current)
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

        string songName = EditorAudioExport.ExportName(openSong?.FilePath ?? "", SongTitle);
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

        ShowDoneNotice(EditorExport.DoneLine(result.Files), result.Warning);
        SaveNoticeFolder = Path.GetDirectoryName(path) ?? "";
    }

    /// <summary>The line of an export or copy that worked; with what the file leaves out it shows as a warning.</summary>
    private void ShowDoneNotice(string line, string warning) =>
        ShowSaveNotice(warning.Length > 0 ? $"{line} {warning}" : line, warning.Length > 0 ? NoticeKind.Warning : NoticeKind.Success);

    /// <summary>File, Export as MusicXML…: the whole song as a .musicxml or .mxl file (EditorMusicXml does the work); what the file leaves out comes as a warning.</summary>
    private void ExportMusicXml()
    {
        if (!CanSave || SongReadyToWrite() is not { } current)
        {
            return;
        }

        string problem = EditorMusicXml.Check(ProductInfo.IsDemo);
        if (problem.Length > 0)
        {
            ShowSaveNotice(problem, NoticeKind.Error);
            return;
        }

        string songName = EditorAudioExport.ExportName(openSong?.FilePath ?? "", SongTitle);
        string? path = Dialogs.PickMusicXmlSavePath(EditorMusicXml.SuggestedName(songName), ExportFolder());
        if (path is null)
        {
            return;
        }

        var result = EditorMusicXml.SaveTo(current.Score, path, ProductInfo.IsDemo, current.Review?.Check);
        if (result.Problem.Length > 0)
        {
            ShowSaveNotice(result.Problem, NoticeKind.Error);
            return;
        }

        string folderLine = EditorExport.SongsFolderLine(Path.GetExtension(path), Path.GetDirectoryName(path) ?? "", folders(), SongsFolderInput());
        string line = $"{EditorExport.DoneLine(result.Files)} {folderLine}".TrimEnd();
        ShowSaveNotice(result.Warning.Length > 0 ? $"{line} {result.Warning}" : line, result.Warning.Length > 0 ? NoticeKind.Warning : NoticeKind.Success);
        SaveNoticeFolder = Path.GetDirectoryName(path) ?? "";
    }

    /// <summary>
    /// File, Export as audio…: the song (all of it or the selected bars, one file or a file for each track) as WAV files made by the app's sampled sound, whatever sound plays
    /// in Settings. The window asks where to save, makes the sound on a pool thread with a progress line and a Stop button, and a stopped export leaves no file.
    /// </summary>
    private void ExportAudio()
    {
        if (!CanSave || transport is not { } player || SongReadyToWrite() is not { } current)
        {
            return;
        }

        var choice = SoundDevice.ChoiceOf();
        string problem = EditorAudioExport.Check(ProductInfo.IsDemo);
        if (problem.Length == 0)
        {
            problem = AudioExportJob.BankProblem(choice, SampledSound.BuiltInBankPath);
        }

        if (problem.Length > 0)
        {
            ShowSaveNotice(problem, NoticeKind.Error);
            return;
        }

        string songName = EditorAudioExport.ExportName(openSong?.FilePath ?? "", SongTitle);
        AudioLeftOut? leftOut = null;
        var result = Dialogs.AskAudioExport(player.HasBarSelection, HasBackingAudio, player.PlaysRepeats, AudioExportJob.BankPathOf(choice, SampledSound.BuiltInBankPath),
            choices => PrepareAudioFiles(current, player, songName, choices, out leftOut));
        if (result is null)
        {
            return;
        }

        if (result.WasStopped)
        {
            ShowSaveNotice(AudioExportJob.StoppedSentence, NoticeKind.Warning);
            return;
        }

        var olderFiles = leftOut?.OlderSearch is { } search ? EditorAudioExport.OlderFiles(search.Folder, search.BaseName, result.Files) : [];
        ShowSaveNotice(EditorAudioExport.DoneSentence(result.Files, leftOut?.TracksWithoutNotes ?? [], olderFiles), NoticeKind.Success);
        SaveNoticeFolder = Path.GetDirectoryName(result.Files[0]) ?? "";
    }

    /// <summary>What an export of every track leaves to say: the tracks without notes, and where to look for older files (null: nowhere).</summary>
    private sealed record AudioLeftOut(IReadOnlyList<string> TracksWithoutNotes, (string Folder, string BaseName)? OlderSearch);

    /// <summary>Asks where to save (the song's title in the Made by ScoreShaper folder to begin with) and, when files are taken, Replace or Keep both; then the files with what plays in each. Null items: stay in the window.</summary>
    private (IReadOnlyList<AudioExportItem>? Items, string Problem) PrepareAudioFiles(EditorScreen current, EditorTransport player, string songName, AudioChoices choices,
        out AudioLeftOut? leftOut)
    {
        leftOut = null;
        var (start, problem) = player.ExportStart(choices.SelectedBarsOnly);
        if (start is null)
        {
            return (null, problem);
        }

        // Which tracks have notes is found out before the file window, so the question counts only the files that will be made.
        var tracks = EditorAudioExport.AllTracks(current.Score);
        var written = choices.EachTrack ? EditorAudioExport.TracksWithNotes(tracks, AudioRender.ChunksWithNotes(start)) : null;
        if (written is { Count: 0 })
        {
            return (null, AudioExportJob.NothingToHearSentence);
        }

        string saveFolder = FolderPaths.Clean(folders().SaveFolder);
        (int First, int Last)? bars = null;
        if (choices.SelectedBarsOnly)
        {
            EditorExport.CheckBars(current.Score, current.Selection.Items.ToList(), ExportRange.Selection, 0, 0, out bars);
        }

        string suggested = EditorAudioExport.SuggestedName(songName + EditorExport.BarsPart(bars));
        string? path = Dialogs.PickAudioSavePath(suggested, Directory.Exists(saveFolder) ? saveFolder : ExportFolder());
        if (path is null)
        {
            return (null, "");
        }

        string folder = Path.GetDirectoryName(path) ?? "";
        string baseName = Path.GetFileNameWithoutExtension(path);
        var plan = EditorAudioExport.Plan(folder, baseName, choices.EachTrack, tracks, written);
        string tooLong = EditorExport.PathProblem(plan.Select(file => file.Path));
        if (tooLong.Length > 0)
        {
            return (null, tooLong);
        }

        var taken = EditorAudioExport.Taken(plan);
        bool keepsBoth = false;
        if (taken.Count > 0)
        {
            var answer = Dialogs.AskThreeWay(EditorAudioExport.TakenQuestion(taken), "Replace", "Keep both");
            if (answer == ThreeWayChoice.Cancel)
            {
                return (null, "");
            }

            if (answer == ThreeWayChoice.Second)
            {
                keepsBoth = true;
                plan = EditorAudioExport.KeepBoth(folder, baseName, choices.EachTrack, tracks, written);
                // The new names are longer.
                tooLong = EditorExport.PathProblem(plan.Select(file => file.Path));
                if (tooLong.Length > 0)
                {
                    return (null, tooLong);
                }
            }
        }

        if (written is not null)
        {
            var withoutNotes = EditorAudioExport.AudibleTracks(current.Score, start.SilentChunks).Where(track => !written.Contains(track.Track)).Select(track => track.Name).ToList();
            // After Keep both the older files were kept on purpose, so they are not named.
            leftOut = new AudioLeftOut(withoutNotes, keepsBoth ? null : (folder, baseName));
        }

        int trackCount = current.Score.Tracks.Count;
        return ([.. plan.Select(file => new AudioExportItem(file.Path, file.Track is { } track ? start with { SilentChunks = EditorAudioExport.SilentExcept(trackCount, track) } : start, file.Track is not null))], "");
    }

    /// <summary>File, Save as template…: asks a name and keeps the tracks of the open song (no music) as a template of New song's Start from list (TemplateStore does the work).</summary>
    private void SaveAsTemplate()
    {
        if (!CanSave || SongReadyToWrite() is not { } current)
        {
            return;
        }

        string? name = Dialogs.AskName("Save as template?\n\nType a name. The template keeps the tracks of this song with their sounds and tunings, not the music, and is listed under Start from in New song.",
            "", templateStore.SaveProblem, "Save");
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
        if (!CanSave || SongReadyToWrite() is not { } current)
        {
            return;
        }

        var (problem, text, warning) = EditorTextTab.Make(current.Score, current.Cursor.Track, ProductInfo.IsDemo);
        if (problem.Length == 0 && !Dialogs.PutOnClipboard(text))
        {
            problem = "Could not copy because another program is using the clipboard. Try again.";
        }

        if (problem.Length > 0)
        {
            ShowSaveNotice(problem, NoticeKind.Error);
            return;
        }

        ShowDoneNotice(EditorTextTab.CopiedLine, warning);
    }
}
