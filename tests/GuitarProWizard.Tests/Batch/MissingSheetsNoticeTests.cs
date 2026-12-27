using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.Tests.Batch;

/// <summary>The notice about missing PDF sheets sends the user to what the window really shows.</summary>
public sealed class MissingSheetsNoticeTests
{
    [Theory]
    [InlineData(1, "1 PDF sheet was not made.")]
    [InlineData(3, "3 PDF sheets were not made.")]
    public void TheNotice_NamesTheStatusOfSuchARowAndNoColumn(int sheets, string start)
    {
        string notice = BatchProcessor.MissingSheetsNotice(sheets);

        string status = StatusWords.Of(FileStatus.Success, DoneKind.SheetMissing);
        Assert.Equal($"{start} The other files of those parts were saved. Select a part marked \"{status}\": the details under the table say why.", notice);
        Assert.DoesNotContain("column", notice, StringComparison.OrdinalIgnoreCase);
    }
}
