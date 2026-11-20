using System.Text.Json;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// How big a run is: Preview says how many files Process will write, and Process asks first above
/// RunSizeNotices.AskAboveFiles. Also the number boxes whose text cannot be read.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The files the last Preview planned, and the settings it ran with ("" = no Preview of the current run).</summary>
    private int previewedFileCount;
    private string previewedSettingsKey = "";

    /// <summary>Fields of number boxes whose text is not a whole number (abc, 4.5, empty); see NumberBoxCheck.</summary>
    private readonly HashSet<string> unreadableNumberFields = [];

    /// <summary>A Preview of the same settings that plans more files than the limit: Process asks before it starts.</summary>
    private bool ConfirmLargeRun()
    {
        bool previewIsCurrent = previewedSettingsKey.Length > 0 && previewedSettingsKey == SettingsKey();
        if (!previewIsCurrent || previewedFileCount <= RunSizeNotices.AskAboveFiles)
        {
            return true;
        }

        return Dialogs.Confirm(RunSizeNotices.AskText(previewedFileCount, FolderPaths.Clean(Settings.OutputFolder)));
    }

    /// <summary>Adds the file count (after a Preview) and the held-note sentence to the notice above the table.</summary>
    private void ShowRunSizeNotices(BatchResult result, bool previewOnly)
    {
        previewedFileCount = previewOnly ? RunSizeNotices.CountFilesToWrite(result) : 0;
        previewedSettingsKey = previewOnly ? SettingsKey() : "";
        string[] lines =
        [
            RunNotice,
            previewOnly ? RunSizeNotices.FileCountLine(result) : "",
            RunSizeNotices.HeldNoteLine(result),
        ];
        RunNotice = string.Join(Environment.NewLine, lines.Where(line => line.Length > 0));
    }

    private string SettingsKey() => JsonSerializer.Serialize(Settings.ToSettings());

    /// <summary>Called by a number box (see NumberBoxCheck) when its text becomes readable or unreadable.</summary>
    public void SetNumberReadable(string field, bool isReadable)
    {
        bool changed = isReadable ? unreadableNumberFields.Remove(field) : unreadableNumberFields.Add(field);
        if (changed)
        {
            CheckSettings();
        }
    }

    /// <summary>An unreadable box shows its own message instead of the range message about the old value, and locks Preview and Process.</summary>
    private List<SettingsProblem> WithUnreadableNumbers(List<SettingsProblem> problems)
    {
        if (unreadableNumberFields.Count == 0)
        {
            return problems;
        }

        List<SettingsProblem> unreadable = unreadableNumberFields
            .Select(SettingsValidator.UnreadableNumberProblem).OfType<SettingsProblem>().ToList();
        List<SettingsProblem> others = problems.Where(problem => unreadable.All(item => item.Field != problem.Field)).ToList();
        return [.. others, .. unreadable];
    }
}
