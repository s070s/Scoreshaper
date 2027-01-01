using System.IO;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>File > Print…: the Print window, then the Windows print dialog (EditorPrint makes the pages; Dialogs.SendToPrinter sends them).</summary>
public sealed partial class EditorViewModel
{
    private void OpenPrint()
    {
        if (!CanSave || SongReadyToWrite() is not { } current)
        {
            return;
        }

        var items = current.Selection.Items.ToList();
        var settings = toolRunner.Settings;
        var onScreen = PartTicks.PartOnScreen(current.Score, current.ShownTracks);
        var request = Dialogs.AskPrint(current.Score, items.Count > 0, settings.Load(EditorPrint.SettingsId), onScreen, PartTicks.HiddenTracksLine(current.Score, current.ShownTracks),
            choice => EditorPrint.Check(current.Score, items, choice, out _));
        if (request is null)
        {
            return;
        }

        settings.Save(EditorPrint.SettingsId, EditorPrint.Remember(request));
        var sheet = sheetSettings().ForEditor(editorSettings());
        var named = request with { SongName = openSong is { FilePath.Length: > 0 } file ? Path.GetFileNameWithoutExtension(file.FilePath) : "" };
        // On a pool thread, so the window stays alive; its progress window is modal, so the song cannot be edited meanwhile.
        var job = WithTheSongAtRest(() => Dialogs.RunWithProgress("Print", (show, cancel) =>
            current.History.ReadGate.Read(() => EditorPrint.Make(current.Score, items, named, sheet, ProductInfo.IsDemo, show, cancel))));
        if (job.WasStopped)
        {
            return;
        }

        if (job.Problem.Length > 0)
        {
            ShowSaveNotice(job.Problem, NoticeKind.Error);
            return;
        }

        if (Dialogs.SendToPrinter(job, out string problem))
        {
            ShowSaveNotice(EditorPrint.SentLine, NoticeKind.Success);
            SaveNoticeFolder = "";
        }
        else if (problem.Length > 0)
        {
            ShowSaveNotice(problem, NoticeKind.Error);
        }
    }

    /// <summary>True while Print or Export reads the song on a pool thread.</summary>
    private bool isMakingFiles;

    /// <summary>The music should have been drawn while <see cref="isMakingFiles"/> was on.</summary>
    private bool isDrawingDue;

    /// <summary>
    /// Runs Print or Export while nothing else changes the song, not even for a moment: drawing hides ties and sets colours in it, so it waits until the
    /// files are made, and so does the backup copy.
    /// </summary>
    private T WithTheSongAtRest<T>(Func<T> making)
    {
        isMakingFiles = true;
        try
        {
            return making();
        }
        finally
        {
            isMakingFiles = false;
            if (isDrawingDue)
            {
                Redraw();
            }
        }
    }
}
