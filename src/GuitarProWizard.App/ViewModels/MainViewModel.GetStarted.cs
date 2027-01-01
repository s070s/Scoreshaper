using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// The "Get started" list in the empty results area (its steps tick themselves when the real action happens; the cross closes it,
/// Help brings it back) and the green notice after the first finished run. Both are kept in the settings (SeenTips).
/// </summary>
public sealed partial class MainViewModel
{
    private const string OpenFolderText = "Open folder";
    private const string OpenFolderHint = "Open the save folder.";

    public ObservableCollection<GetStartedRow> GetStartedRows { get; } = [];

    /// <summary>"2 of 6 done".</summary>
    [ObservableProperty]
    private string getStartedCountText = "";

    /// <summary>The list shows until the cross closes it.</summary>
    public bool ShowGetStarted => !GetStartedList.IsClosed(Settings.CurrentSettings);

    /// <summary>The list is on screen: it follows the empty table, not the text above it.</summary>
    public bool ShowsGetStartedInTable => GetStartedList.ShowsInTable(Settings.CurrentSettings, Results.Count == 0, !IsIdle);

    private void LoadGetStartedRows()
    {
        GetStartedRows.Clear();
        foreach (GetStartedStep step in GetStartedList.Steps)
        {
            GetStartedRows.Add(new GetStartedRow(step, GetStartedList.IsDone(Settings.CurrentSettings, step)));
        }

        GetStartedCountText = GetStartedList.CountText(Settings.CurrentSettings);
    }

    /// <summary>
    /// The whole settings object was put back: every part that holds something of it, and not only reads it when asked, shows it again. A later tip or
    /// page is added here.
    /// </summary>
    private void ShowReplacedSettings()
    {
        LoadGetStartedRows();
        OnPropertyChanged(nameof(ShowGetStarted));
        OnPropertyChanged(nameof(ShowsGetStartedInTable));
        OnPropertyChanged(nameof(ShowDragHint));
        OnPropertyChanged(nameof(ShowDragTip));
        OnPropertyChanged(nameof(ShowEditorTip));
        OnPropertyChanged(nameof(ShowAudioTip));
        Midi.ShowChoice();
        SoundPage.ShowChoice();
        Editor.SettingsReplaced();
    }

    /// <summary>Ticks a step of the list the first time its action happens (a second time changes nothing).</summary>
    private void MarkStarted(GetStartedStep step)
    {
        if (!GetStartedList.MarkDone(Settings.CurrentSettings, step))
        {
            return;
        }

        GetStartedRows.First(row => row.Step == step).IsDone = true;
        GetStartedCountText = GetStartedList.CountText(Settings.CurrentSettings);
        SaveLastSettings();
    }

    [RelayCommand]
    private void CloseGetStarted()
    {
        GetStartedList.Close(Settings.CurrentSettings);
        OnPropertyChanged(nameof(ShowGetStarted));
        OnPropertyChanged(nameof(ShowsGetStartedInTable));
        SaveLastSettings();
    }

    /// <summary>Help: the list shows again in the empty results area.</summary>
    [RelayCommand]
    private void ShowGetStartedAgain()
    {
        // The list lives on the Start page; from the Editor or Audio area it must take the musician there.
        ShowArea(AppArea.Start);
        if (SelectedArea != AppArea.Start)
        {
            return;
        }

        GetStartedList.Reopen(Settings.CurrentSettings);
        OnPropertyChanged(nameof(ShowGetStarted));
        OnPropertyChanged(nameof(ShowsGetStartedInTable));
        SaveLastSettings();

        // With results on screen the list has no room; say where it went so the menu item never seems to do nothing.
        bool noticeAlreadyShown = RunNotices.Any(notice => notice.Text == GetStartedBackText);
        if (!ShowsGetStartedInTable && !noticeAlreadyShown)
        {
            RunNotices.Add(new NoticeItem(GetStartedBackText, NoticeKind.Info));
        }
    }

    private const string GetStartedBackText = "The Get started list is back. It shows when the results table is empty and nothing runs or is watched.";

    /// <summary>A finished Preview or Process ticks its step; the first finished Process run that made parts gets the green notice, once.</summary>
    private void RecordFinishedRun(BatchResult result, bool isCatalogRun)
    {
        // "Move chosen songs" after a Preview leaves the page a plan, but it wrote files: that is a Process.
        int partsWritten = SecondPass.PartsMade(result, countPlanned: false);
        bool isPreview = DoneLabel == ReadyWord && partsWritten == 0;
        if (result.Files.Count > 0 && !result.WasCancelled)
        {
            MarkStarted(isPreview ? GetStartedStep.Preview : GetStartedStep.Process);
        }

        int partsMade = isCatalogRun ? 0 : partsWritten;
        if (!GetStartedList.ShouldShowFirstRunNotice(Settings.CurrentSettings, isPreview, result.WasCancelled, partsMade))
        {
            return;
        }

        GetStartedList.MarkFirstRunNoticeSeen(Settings.CurrentSettings);
        SaveLastSettings();
        RunNotices.Insert(0, new NoticeItem(GetStartedList.FirstRunNoticeText, NoticeKind.Success, OpenFolderText, OpenOutputFolderCommand, OpenFolderHint));
    }
}
