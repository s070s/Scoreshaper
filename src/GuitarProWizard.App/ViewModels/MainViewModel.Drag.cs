using System.Collections.Specialized;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using CommunityToolkit.Mvvm.Input;
using GuitarProWizard.Core.Export;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// Drag parts into a music program, and Copy as MIDI: the selected rows become a list of MIDI files. The list is prepared in the
/// background shortly after the selection settles, so the drag itself starts at once (a part saved only as Guitar Pro needs its MIDI made first).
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

    /// <summary>The selected rows in table order (a song row stands for all its parts).</summary>
    private IReadOnlyList<ResultRow> selectedRows = [];

    /// <summary>The list made for <see cref="preparedFor"/>; null while it is not ready.</summary>
    private DragList? preparedList;

    private IReadOnlyList<ResultRow> preparedFor = [];

    private CancellationTokenSource? dragPreparation;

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
        dragPreparation?.Cancel();
        dragPreparation?.Dispose();
        dragPreparation = null;
        if (rows.Count == 0)
        {
            return;
        }

        dragPreparation = new CancellationTokenSource();
        _ = PrepareDragListAsync(rows, dragPreparation.Token);
    }

    private async Task PrepareDragListAsync(IReadOnlyList<ResultRow> rows, CancellationToken token)
    {
        try
        {
            await Task.Delay(DragPrepareDelay, token);
            List<DragRow> dragRows = DragRowsOf(rows);
            string saveFolder = resultsSaveFolder;
            DragList list = await Task.Run(() => CollectLocked(dragRows, saveFolder), token);
            if (!token.IsCancellationRequested)
            {
                preparedFor = rows;
                preparedList = list;
            }
        }
        catch (OperationCanceledException)
        {
            // The selection changed again: the next change prepares its own list.
        }
        catch (Exception)
        {
            // Preparing ahead is only a speed-up: the drag or copy prepares the list again and shows the problem then.
        }
    }

    /// <summary>The MIDI files of the selected rows: the prepared list when it belongs to this selection, else it is made now. Never throws.</summary>
    public DragList GetDragList()
    {
        DragList? ready = preparedList;
        if (ready != null && preparedFor == selectedRows)
        {
            return ready;
        }

        try
        {
            return CollectLocked(DragRowsOf(selectedRows), resultsSaveFolder);
        }
        catch (Exception exception)
        {
            return new DragList { LeftOutCount = selectedRows.Count, LeftOutText = $"Nothing could be prepared: {exception.Message}" };
        }
    }

    private DragList CollectLocked(IReadOnlyList<DragRow> dragRows, string saveFolder)
    {
        lock (dragLock)
        {
            return DragMidi.Collect(dragRows, saveFolder);
        }
    }

    /// <summary>
    /// One row for each part to drag: a song row with parts stands for its written parts (not the ones left out as repeats), each
    /// part once; a song row without parts stands for itself (so its reason shows).
    /// </summary>
    private List<DragRow> DragRowsOf(IReadOnlyList<ResultRow> selected)
    {
        ILookup<string, ResultRow>? partsOfSong = selected.Any(row => row.HasParts)
            ? Results.Where(row => !row.IsSongRow && !row.IsSkipped).ToLookup(row => row.File)
            : null;
        var seen = new HashSet<ResultRow>();
        var dragRows = new List<DragRow>();
        foreach (ResultRow row in selected)
        {
            IEnumerable<ResultRow> rowsToDrag = row.HasParts ? partsOfSong![row.File] : [row];
            dragRows.AddRange(rowsToDrag.Where(seen.Add).Select(part => part.ToDragRow()));
        }

        return dragRows;
    }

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

    /// <summary>Ctrl+C and "Copy as MIDI": puts the selected parts' MIDI files on the clipboard, to paste into a folder or a music program.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedRows))]
    private void CopyAsMidi()
    {
        DragList list = GetDragList();
        if (list.Paths.Count == 0)
        {
            ShowDragNotice(list.LeftOutText.Length > 0 ? list.LeftOutText : NothingToCopyText);
            return;
        }

        try
        {
            Clipboard.SetDataObject(FileDataOf(list.Paths), true);
            ShowDragNotice(list.LeftOutText);
        }
        catch (ExternalException)
        {
            // Another program holds the clipboard at this moment.
            ShowDragNotice(ClipboardBusyText);
        }
    }
}
