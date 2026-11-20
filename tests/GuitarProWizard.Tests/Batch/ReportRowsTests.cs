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
    public void PartWhoseSheetIsMissing_IsDoneWithTheSheetMissingKind()
    {
        var file = new FileReport { RelativePath = "a.gp", Status = FileStatus.Success };
        file.Parts.Add(new PartReport { PartNumber = 1, Status = FileStatus.Success, SheetsMissing = 1, Warnings = ["PDF sheet not made: no."] });
        file.Parts.Add(new PartReport { PartNumber = 2, Status = FileStatus.Success });

        var rows = ReportRows.Of(file);

        Assert.Equal([DoneKind.SheetMissing, DoneKind.Plain], rows.Select(row => row.DoneKind));
        Assert.Equal(DoneKind.SheetMissing, file.DoneKind);
        Assert.Equal("Done, sheet missing", StatusWords.Of(FileStatus.Success, rows[0].DoneKind));
    }

    [Fact]
    public void SongWithAWarning_IsDoneCheck_AndWithOnlyNothingChangedNotes_IsDoneUnchanged()
    {
        var checkFile = new FileReport { RelativePath = "a.gp", Status = FileStatus.Success, Warnings = ["Drums: 12 notes could not be written."] };
        checkFile.Parts.Add(new PartReport { PartNumber = 1, Status = FileStatus.Success });
        var unchangedFile = new FileReport { RelativePath = "b.gp", Status = FileStatus.Success, Warnings = ["Remove: no tracks match \"Drums\", so nothing changed."] };
        unchangedFile.Parts.Add(new PartReport { PartNumber = 1, Status = FileStatus.Success });
        var changedFile = new FileReport { RelativePath = "c.gp", Status = FileStatus.Success, Warnings = ["Already in standard tuning (Guitar)"], Changes = ["Moved up 2 semitones"] };
        changedFile.Parts.Add(new PartReport { PartNumber = 1, Status = FileStatus.Success });

        Assert.Equal(DoneKind.Check, ReportRows.Of(checkFile)[0].DoneKind);
        Assert.Equal("Done, check", StatusWords.Of(FileStatus.Success, checkFile.DoneKind));
        Assert.Equal(DoneKind.Unchanged, ReportRows.Of(unchangedFile)[0].DoneKind);
        Assert.Equal(DoneKind.Plain, ReportRows.Of(changedFile)[0].DoneKind);
    }

    [Fact]
    public void SongCutIntoSeveralParts_IsNeverDoneUnchanged()
    {
        var file = new FileReport { RelativePath = "a.gp", Status = FileStatus.Success, Warnings = ["Remove: no tracks match \"Drums\", so nothing changed."] };
        file.Parts.Add(new PartReport { PartNumber = 1, Status = FileStatus.Success });
        file.Parts.Add(new PartReport { PartNumber = 2, Status = FileStatus.Success });

        Assert.Equal(DoneKind.Plain, file.DoneKind);
        Assert.Equal(DoneKind.Plain, ReportRows.Of(file)[0].DoneKind);
    }

    [Fact]
    public void FailedNotice_PromisesTheOriginalsOnlyWhenNoCopyReallyWentToTheRecycleBin()
    {
        var moved = new FileReport { RelativePath = "copy.gp", Status = FileStatus.Skipped, ExactCopyOf = "a.gp", Reason = "Exact copy of a.gp" + LibraryChecks.MovedToRecycleBinEnding };
        var notMoved = new FileReport { RelativePath = "copy.gp", Status = FileStatus.Skipped, ExactCopyOf = "a.gp", Reason = "Exact copy of a.gp; it could not be moved to the Recycle Bin: no." };
        var failed = new FileReport { RelativePath = "bad.gp", Status = FileStatus.Failed };

        Assert.Equal("", new BatchResult { Files = [moved] }.FailedNotice());
        Assert.Equal("1 of 2 songs could not be made. Your original songs were not changed.", new BatchResult { Files = [notMoved, failed] }.FailedNotice());
        Assert.Equal("1 of 2 songs could not be made. The songs that could not be made were not changed.", new BatchResult { Files = [moved, failed] }.FailedNotice());
    }

    [Fact]
    public void ReportCsv_WritesOutputsRelativeToTheSaveFolder_BarsAsWords_AndTheAppsStatusWords()
    {
        string saveFolder = Path.Combine(Path.GetTempPath(), "save folder");
        string written = Path.Combine(saveFolder, "song", "song - 01.gp");
        var file = new FileReport { RelativePath = "a.gp", Status = FileStatus.Success, Warnings = ["Drums: 12 notes could not be written."] };
        file.Parts.Add(new PartReport
        {
            PartNumber = 1, Status = FileStatus.Success, OriginalBars = "1-4", Outputs = [written, "song - 01.mid (exists, skipped)"],
        });

        string[] lines = ReportWriter.BuildCsv([file], saveFolder).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        Assert.StartsWith("\"Song\",\"New files\",\"Status\",\"Bars\",\"Section\",\"Cut at\"", lines[0], StringComparison.Ordinal);
        Assert.StartsWith($"\"a.gp\",\"{Path.Combine("song", "song - 01.gp")} | song - 01.mid (exists, skipped)\",\"Done, check\",\"bars 1-4\"", lines[1], StringComparison.Ordinal);
        Assert.DoesNotContain(saveFolder, lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void PreviewRowWithAWarning_IsReadyCheck()
    {
        var file = new FileReport { RelativePath = "a.gp", Status = FileStatus.Success, Warnings = ["Drums: 12 notes could not be written."] };
        file.Parts.Add(new PartReport { PartNumber = 1, Status = FileStatus.Pending });

        var row = ReportRows.Of(file)[0];

        Assert.Equal("Ready, check", StatusWords.Of(FileStatus.Pending, row.DoneKind));
    }

    [Fact]
    public void StoppedSong_GetsASongRowWithItsReason()
    {
        var file = new FileReport { RelativePath = "d.gp", Status = FileStatus.Cancelled, Reason = "1 of 3 parts written before you stopped the run." };
        file.Parts.Add(new PartReport { PartNumber = 1, Status = FileStatus.Success });
        file.Parts.Add(new PartReport { PartNumber = 2, Status = FileStatus.Cancelled });

        var rows = ReportRows.Of(file);

        Assert.Equal(3, rows.Count);
        Assert.Null(rows[^1].Part);
        Assert.Equal(file.Reason, rows[^1].Reason);
        Assert.True(file.IsPartlyWritten);
    }

    [Fact]
    public void FailedFirst_PutsFailedSongsBeforeTheOthers_AndKeepsEachGroupsOrder()
    {
        var files = new List<FileReport>
        {
            new() { RelativePath = "a.gp", Status = FileStatus.Success },
            new() { RelativePath = "b.gp", Status = FileStatus.Failed },
            new() { RelativePath = "c.gp", Status = FileStatus.Skipped },
            new() { RelativePath = "d.gp", Status = FileStatus.Failed },
            new() { RelativePath = "e.gp", Status = FileStatus.Success },
        };

        var ordered = ReportRows.FailedFirst(files);

        Assert.Equal(["b.gp", "d.gp", "a.gp", "c.gp", "e.gp"], ordered.Select(file => file.RelativePath));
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
