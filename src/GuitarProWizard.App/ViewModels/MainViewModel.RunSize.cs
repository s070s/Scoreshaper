using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// How big a run is: Preview says how many files Process will write, and Process asks first above
/// RunSizeNotices.AskAboveFiles (or, with no Preview of these settings, in the middle of the run). Also the number
/// boxes whose text cannot be read.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The file count, held-note and stopped-early lines above the table; a notice of its own, so a failed song never turns it red.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlanLine), nameof(ShowSizeLine))]
    private string runSizeNotice = "";

    /// <summary>True when the question before the run was asked, so the run does not ask again in the middle.</summary>
    private bool askedBeforeRun;

    /// <summary>The files the last Preview planned, and the settings it ran with ("" = no Preview of the current run).</summary>
    private int previewedFileCount;
    private string previewedSettingsKey = "";

    /// <summary>Fields of number boxes whose text is not a whole number (abc, 4.5, empty); see NumberBoxCheck.</summary>
    private readonly HashSet<string> unreadableNumberFields = [];

    /// <summary>A Preview of the same settings that plans more files than the limit: Process asks before it starts.</summary>
    private bool ConfirmLargeRun()
    {
        askedBeforeRun = false;
        bool previewIsCurrent = previewedSettingsKey.Length > 0 && previewedSettingsKey == SettingsKey();
        if (!previewIsCurrent || previewedFileCount <= RunSizeNotices.AskAboveFiles)
        {
            return true;
        }

        askedBeforeRun = true;
        return Dialogs.Ask(RunSizeNotices.AskText(previewedFileCount, FolderPaths.Clean(Settings.OutputFolder)), "Continue");
    }

    /// <summary>
    /// For a Process run that no Preview has sized: the run pauses before the part that would pass the limit and asks
    /// once; "No" stops it like Cancel. Null when no question is needed (Preview, watching, or already asked).
    /// </summary>
    private RunSizeGuard? NewSizeGuard(bool previewOnly, bool isWatchBatch, CancellationTokenSource runCancellation)
    {
        if (previewOnly || isWatchBatch || askedBeforeRun)
        {
            return null;
        }

        string saveFolder = FolderPaths.Clean(Settings.OutputFolder);
        Dispatcher dispatcher = Application.Current.Dispatcher;
        return new RunSizeGuard(
            RunSizeNotices.AskAboveFiles,
            filesWritten => dispatcher.Invoke(() => StayAwake.Wishes.WhileAsking(() => Dialogs.Ask(RunSizeNotices.MidRunAskText(filesWritten, saveFolder), "Continue", isAskedByJob: true))),
            () =>
            {
                runCancellation.Cancel();
                dispatcher.Invoke(() => IsStopping = true);
            });
    }

    /// <summary>
    /// Before Process moves exact copies to the Recycle Bin the run asks once ("Move 2 identical copies to the Recycle Bin?
    /// Kept: Alpha.atex"); "No" leaves the copies where they are. Preview and other copy settings never ask.
    /// </summary>
    private static RecycleBinQuestion NewRecycleBinQuestion()
    {
        Dispatcher dispatcher = Application.Current.Dispatcher;
        return new RecycleBinQuestion(question => dispatcher.Invoke(() => StayAwake.Wishes.WhileAsking(() => Dialogs.Ask(question, "Move copies", removesFiles: true, isAskedByJob: true))));
    }

    /// <summary>The file count (after a Preview), the held-note sentence and the stopped-early sentence.</summary>
    private void ShowRunSizeNotices(BatchResult result, bool previewOnly, RunSizeGuard? sizeGuard)
    {
        int? songLimit = ProductInfo.SongsPerRunLimit;
        previewedFileCount = RunSizeNotices.PreviewedFiles(result, previewOnly);
        bool isWholePreview = previewOnly && !result.WasCancelled;
        previewedSettingsKey = isWholePreview ? SettingsKey() : "";
        string[] lines =
        [
            previewOnly ? RunSizeNotices.FileCountLine(result, songLimit) : "",
            RunSizeNotices.HeldNoteLine(result),
            sizeGuard is { WasStopped: true } ? RunSizeNotices.StoppedLine(sizeGuard.FilesWritten) : "",
        ];
        RunSizeNotice = string.Join(Environment.NewLine, lines.Where(line => line.Length > 0));
    }

    private string SettingsKey() => PersonalSettings.RunKey(Settings.ToSettings());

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
        List<SettingsProblem> unreadable = unreadableNumberFields
            .Select(SettingsValidator.UnreadableNumberProblem).OfType<SettingsProblem>().ToList();
        for (int index = 0; index < Settings.Operations.Count; index++)
        {
            if (Settings.Operations[index].CopiesAreUnreadable)
            {
                unreadable.Add(SettingsValidator.UnreadableCopiesProblem(index));
            }
        }

        if (unreadable.Count == 0)
        {
            return problems;
        }

        List<SettingsProblem> others = problems.Where(problem => unreadable.All(item => item.Field != problem.Field)).ToList();
        return [.. others, .. unreadable];
    }
}
