using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.Tests.Batch;

public class ReportRowsTests
{
    [Fact]
    public void SongWarningsShowOnceOnTheFirstRow()
    {
        var file = new FileReport { RelativePath = "a.gp", Status = FileStatus.Success, Warnings = ["Bar 2: a tempo of 0 BPM was ignored."] };
        file.Parts.Add(new PartReport { PartNumber = 1, Status = FileStatus.Success, Warnings = ["part warning"] });
        file.Parts.Add(new PartReport { PartNumber = 2, Status = FileStatus.Success });

        var rows = ReportRows.Of(file);

        Assert.Equal(2, rows.Count);
        Assert.Equal(["Bar 2: a tempo of 0 BPM was ignored.", "part warning"], rows[0].Warnings);
        Assert.Empty(rows[1].Warnings);
    }

    [Fact]
    public void FailureThatNoPartExplainsGetsASongRow()
    {
        var file = new FileReport { RelativePath = "b.gp", Status = FileStatus.Failed, Reason = "Could not read this file." };
        file.Parts.Add(new PartReport { PartNumber = 1, Status = FileStatus.Success });

        var rows = ReportRows.Of(file);

        Assert.Null(rows[^1].Part);
        Assert.Equal("Could not read this file.", rows[^1].Reason);
    }
}
