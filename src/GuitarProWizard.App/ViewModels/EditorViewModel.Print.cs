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
        var request = Dialogs.AskPrint(current.Score, items.Count > 0, settings.Load(EditorPrint.SettingsId));
        if (request is null)
        {
            return;
        }

        settings.Save(EditorPrint.SettingsId, EditorPrint.Remember(request));
        var sheet = new SheetSettings().WithConcertPitch(editorSettings().ConcertPitch);
        var job = EditorPrint.Make(current.Score, items, request, sheet, ProductInfo.IsDemo);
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
}
