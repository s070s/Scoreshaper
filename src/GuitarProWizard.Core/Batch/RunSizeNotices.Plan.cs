namespace GuitarProWizard.Core.Batch;

/// <summary>The sentence on the card after a Preview, which knows whether the plan holds a file to make.</summary>
public static partial class RunSizeNotices
{
    private const string NothingToMakeSentence = "This is the plan. Process would make no new files; the rows below say why.";

    /// <summary>
    /// The first sentence of the card after a Preview. A stopped Preview and one of the Demo have not looked at every song, and a catalogue counts no
    /// song files, so both keep the sentence of <see cref="PlanNotice"/> when no file is planned.
    /// </summary>
    public static string PlanLine(BatchResult preview, bool isCatalogOnly = false)
    {
        bool hasNothingToMake = !preview.WasCancelled && !isCatalogOnly && CountFilesToWrite(preview) == 0
            && !preview.Files.Any(file => file.Reason == BatchProcessor.NotInPreviewReason);
        return hasNothingToMake ? NothingToMakeSentence : PlanNotice(preview.WasCancelled, isCatalogOnly);
    }

    /// <summary>Whether the Process button stands beside this sentence of the card ("" = there is no plan).</summary>
    public static bool OffersProcess(string planLine) => planLine.Length > 0 && planLine != NothingToMakeSentence;
}
