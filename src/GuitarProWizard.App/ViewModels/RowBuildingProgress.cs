using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// Builds the table rows of a finished song on the thread that reports (the run's), where the song's report no longer changes,
/// then hands the progress and the ready rows to the window's thread. The window never reads a report the run may still change.
/// </summary>
internal sealed class RowBuildingProgress(Action<BatchProgress, IReadOnlyList<ResultRow>> show) : IProgress<BatchProgress>
{
    // Taken where the object is made: the window's thread.
    private readonly SynchronizationContext? windowContext = SynchronizationContext.Current;

    public void Report(BatchProgress value)
    {
        IReadOnlyList<ResultRow> rows = value.FinishedFile == null ? [] : ResultRow.FromFileReport(value.FinishedFile).ToList();
        if (windowContext == null)
        {
            show(value, rows);
            return;
        }

        windowContext.Post(_ => show(value, rows), null);
    }
}
