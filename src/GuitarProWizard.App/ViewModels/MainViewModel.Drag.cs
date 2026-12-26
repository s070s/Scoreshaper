using System.Collections.Specialized;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// Drag parts into a music program, and Copy as MIDI: the selected rows become a list of MIDI files (a song row gives one file of
/// the whole song, the selected parts one joined file). For a small selection the list is prepared in the background shortly after
/// it settles, so the drag itself starts at once (a part saved only as Guitar Pro needs its MIDI made first); for a big one it is
/// made when a drag or a copy asks, and never on the window's thread.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>How long the selection must stay the same before the MIDI files are prepared (a Shift-click down a long list changes it many times).</summary>
    private static readonly TimeSpan DragPrepareDelay = TimeSpan.FromMilliseconds(150);

    private const string PreferredDropEffectFormat = "Preferred DropEffect";
    private const string NothingToCopyText = "Nothing was copied: no selected part has a MIDI file.";
    private const string ClipboardBusyText = "Nothing was copied: another program is using the clipboard. Try again in a moment.";

    /// <summary>The save folder of the shown results, kept when the run starts: the setting may change afterwards, the files stay where they were made.</summary>
    private string resultsSaveFolder = "";

    /// <summary>The settings and start time of the run that made the shown results: a dragged song is made with the run's changes.</summary>
    private WizardSettings resultsSettings = new();

    private DateTime resultsStartedUtc = DateTime.UtcNow;

    /// <summary>The selected rows in table order (a song row stands for its whole song).</summary>
    private IReadOnlyList<ResultRow> selectedRows = [];

    /// <summary>The list made for <see cref="preparedFor"/>; null while it is not ready.</summary>
    private DragList? preparedList;

    private IReadOnlyList<ResultRow> preparedFor = [];

    private CancellationTokenSource? dragPreparation;

    /// <summary>The preparation of the selected rows; its result is null when the selection changed first.</summary>
    private Task<DragList?>? preparing;

    /// <summary>Two lists are never made at once: both could write the same MIDI file.</summary>
    private readonly object dragLock = new();

    /// <summary>The drag notice among the run's notices; it is replaced on each drag or copy and goes with the notices when new results come.</summary>
    private NoticeItem? dragNotice;

    /// <summary>The window tells the selected rows, in table order, each time the selection changes.</summary>
    public void SetSelectedRows(IReadOnlyList<ResultRow> rows)
    {
        selectedRows = rows;
        preparedList = null;
        CopyAsMidiCommand.NotifyCanExecuteChanged();
        StopPreparing();
        if (rows.Count > 0 && DragSelection.IsPreparedAhead(rows.Count))
        {
            _ = PrepareAsync(DragPrepareDelay);
        }
    }

    private void StopPreparing()
    {
        dragPreparation?.Cancel();
        dragPreparation?.Dispose();
        dragPreparation = null;
        preparing = null;
        // A line about the files of the old selection has nothing left to say.
        if (dragNotice?.Text is DragSelection.PreparingText or DragSelection.PreparingForDragText or DragSelection.ReadyToDragText)
        {
            ShowDragNotice("");
        }
    }

    /// <summary>Starts making the list of the selected rows in the background; one already at work is handed back.</summary>
    private Task<DragList?> PrepareAsync(TimeSpan delay)
    {
        if (preparing is { IsCompleted: false })
        {
            return preparing;
        }

        dragPreparation?.Dispose();
        dragPreparation = new CancellationTokenSource();
        preparing = PrepareDragListAsync(selectedRows, delay, dragPreparation.Token);
        return preparing;
    }

    private async Task<DragList?> PrepareDragListAsync(IReadOnlyList<ResultRow> rows, TimeSpan delay, CancellationToken token)
    {
        try
        {
            await Task.Delay(delay, token);
            List<DragRow> dragRows = DragRowsOf(rows);
            DragJob job = NewDragJob();
            int gapBars = Settings.DragGapBars;
            DragList list = await Task.Run(() => CollectLocked(dragRows, job, gapBars, token), token);
            token.ThrowIfCancellationRequested();
            preparedFor = rows;
            preparedList = list;
            return list;
        }
        catch (OperationCanceledException)
        {
            // The selection changed again: the next change prepares its own list.
            return null;
        }
        catch (Exception exception)
        {
            // Not kept, so the next drag or copy tries again.
            return CouldNotPrepare(exception, rows.Count);
        }
    }

    private static DragList CouldNotPrepare(Exception exception, int rowCount) =>
        new() { LeftOutCount = rowCount, LeftOutText = ErrorText.Describe(exception, "Nothing could be prepared", ErrorText.TryAgainOrSupport) };

    /// <summary>The prepared list when it belongs to this selection and no file behind it changed since (a song saved in the Editor).</summary>
    private DragList? ReadyList() => preparedList is { } ready && preparedFor == selectedRows && ready.StillFits() ? ready : null;

    /// <summary>
    /// The MIDI files of the selected rows: the prepared list, else one made now for a small selection. A big one is only started
    /// here, and the list handed back holds no file and says to drag again. Never throws.
    /// </summary>
    public DragList GetDragList()
    {
        if (ReadyList() is { } ready)
        {
            return ready.WithJoinedFile();
        }

        if (!DragSelection.IsPreparedAhead(selectedRows.Count))
        {
            _ = PrepareForDragAsync();
            return new DragList { LeftOutText = DragSelection.PreparingForDragText };
        }

        try
        {
            return CollectLocked(DragRowsOf(selectedRows), NewDragJob(), Settings.DragGapBars, CancellationToken.None).WithJoinedFile();
        }
        catch (Exception exception)
        {
            return CouldNotPrepare(exception, selectedRows.Count);
        }
    }

    private async Task PrepareForDragAsync()
    {
        DragList? list = await PrepareAsync(TimeSpan.Zero);
        if (list is not null)
        {
            ShowDragNotice(list.HasFiles ? DragSelection.ReadyToDragText : list.LeftOutText);
        }
    }

    /// <summary>For a copy of many rows: made in the background with a "Preparing" line; null when the selection changed first.</summary>
    private async Task<DragList?> PrepareForCopyAsync()
    {
        if (ReadyList() is { } ready)
        {
            return ready;
        }

        ShowDragNotice(DragSelection.PreparingText);
        return await PrepareAsync(TimeSpan.Zero);
    }

    private DragJob NewDragJob() => new(resultsSettings, resultsSaveFolder, resultsStartedUtc);

    /// <summary>The gap setting is read when the list is made, so a change in All settings counts for the next drag without a new run.</summary>
    private DragList CollectLocked(IReadOnlyList<DragRow> dragRows, DragJob job, int gapBars, CancellationToken stop)
    {
        lock (dragLock)
        {
            job.Settings.Output.DragGapBars = gapBars;
            return DragSelection.Prepare(dragRows, job, null, stop);
        }
    }

    /// <summary>One row for each selected row, in table order, each once: a song row stands for its whole song, a part row for itself.</summary>
    private static List<DragRow> DragRowsOf(IReadOnlyList<ResultRow> selected) =>
        selected.Distinct().Select(row => row.ToDragRow()).ToList();

    /// <summary>Shows the sentence about the rows left out, in place of the one of the last drag or copy; no sentence takes the old one away.</summary>
    public void ShowDragNotice(string text)
    {
        if (dragNotice != null)
        {
            RunNotices.Remove(dragNotice);
            dragNotice = null;
        }

        if (text.Length == 0)
        {
            return;
        }

        dragNotice = new NoticeItem(text, NoticeKind.Warning);
        RunNotices.Add(dragNotice);
    }

    /// <summary>The files as a Windows file drop that a music program or Explorer copies (never moves) from.</summary>
    public static DataObject FileDataOf(IReadOnlyList<string> paths)
    {
        var files = new StringCollection();
        files.AddRange([.. paths]);
        var data = new DataObject();
        data.SetFileDropList(files);
        data.SetData(PreferredDropEffectFormat, new MemoryStream(BitConverter.GetBytes((int)DragDropEffects.Copy)));
        return data;
    }

    private bool HasSelectedRows() => selectedRows.Count > 0;

    /// <summary>The toast after "Copy as MIDI": how many files are on the clipboard and what to do with them.</summary>
    public static string CopiedAsMidiText(int fileCount) =>
        $"Copied {(fileCount == 1 ? "1 MIDI file" : $"{fileCount} MIDI files")}. Paste {(fileCount == 1 ? "it" : "them")} into a folder or your music program.";

    /// <summary>Ctrl+C and "Copy as MIDI": puts the selected parts' MIDI files on the clipboard, to paste into a folder or a music program.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedRows))]
    private async Task CopyAsMidiAsync()
    {
        DragList? list = DragSelection.IsPreparedAhead(selectedRows.Count) ? GetDragList() : await PrepareForCopyAsync();
        if (list is null)
        {
            return;
        }

        // Many rows were only made ready: the copy is what writes their joined file.
        list = list.WithJoinedFile();
        if (list.Paths.Count == 0)
        {
            ShowDragNotice(list.LeftOutText.Length > 0 ? list.LeftOutText : NothingToCopyText);
            return;
        }

        try
        {
            Clipboard.SetDataObject(FileDataOf(list.Paths), true);
            ShowDragNotice(list.LeftOutText);
            ToastRequested?.Invoke(CopiedAsMidiText(list.Paths.Count), false);
        }
        catch (ExternalException)
        {
            // Another program holds the clipboard at this moment.
            ShowDragNotice(ClipboardBusyText);
        }
    }
}
