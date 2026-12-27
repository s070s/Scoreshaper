namespace GuitarProWizard.Core.Batch;

public static partial class RunSizeNotices
{
    /// <summary>
    /// The files the question before Process may take as the size of the whole run: those of a Preview that finished. 0 for a Process run
    /// and for a stopped Preview, which planned only some of the songs.
    /// </summary>
    public static int PreviewedFiles(BatchResult result, bool previewOnly) => previewOnly && !result.WasCancelled ? CountFilesToWrite(result) : 0;
}
