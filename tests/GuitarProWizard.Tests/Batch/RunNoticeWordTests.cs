using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.Tests.Batch;

/// <summary>Sentences after a run that have to agree with their number.</summary>
public sealed class RunNoticeWordTests
{
    [Theory]
    [InlineData(1, "1 save is stuck in the background and keeps the processor busy. Close and reopen the app to free it.")]
    [InlineData(2, "2 saves are stuck in the background and keep the processor busy. Close and reopen the app to free it.")]
    public void StuckSaves_AgreeWithTheirNumber(int stuck, string sentence) => Assert.Equal(sentence, BatchProcessor.StuckSavesNotice(stuck));

    [Theory]
    [InlineData(1, "1 folder could not be opened, so its songs were left out: Old.")]
    [InlineData(2, "2 folders could not be opened, so their songs were left out: Old.")]
    public void FoldersThatStayedShut_AgreeWithTheirNumber(int folders, string sentence) =>
        Assert.Equal(sentence, BatchProcessor.UnreadableFoldersNotice(folders, "Old"));
}
