using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Tests.Batch;

public sealed class RunSizeNoticesTests
{
    private static readonly string[] SongNames = ["c.gp", "a.gp", "b.gp"];
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "sheets");

    private static PartReport PlannedPart(int files)
    {
        var part = new PartReport { Status = FileStatus.Pending };
        for (int index = 0; index < files; index++)
        {
            part.Outputs.Add(Path.Combine(Folder, $"part {index}.gp"));
        }

        return part;
    }

    private static FileReport Song(params PartReport[] parts) => new() { Status = FileStatus.Success, Parts = [.. parts] };

    [Fact]
    public void FileCountLine_OfAStoppedPreview_SaysAtLeastAndHowFarItCame()
    {
        var stopped = new FileReport { Status = FileStatus.Cancelled };
        var preview = new BatchResult { Files = [Song(PlannedPart(1)), stopped, stopped], WasCancelled = true };

        Assert.Equal("Process will write at least 1 file: the Preview was stopped after 1 of 3 songs.", RunSizeNotices.FileCountLine(preview));
    }

    [Theory]
    [InlineData(false, "This is the plan. Nothing was written. Press Process to make the files.")]
    [InlineData(true, "This is only a part of the plan. Nothing was written. Press Process to make the files.")]
    public void PlanNotice_SaysWhetherThePlanIsWhole(bool wasStopped, string expected) =>
        Assert.Equal(expected, RunSizeNotices.PlanNotice(wasStopped));

    [Theory]
    [InlineData(true, "Preview stopped by you: 1 song is only partly looked at, 2 songs were not started. Nothing was written.")]
    [InlineData(false, "Stopped by you: 1 song is only partly written, 2 songs were not started. Finished files are kept.")]
    public void StoppedNotice_OfAPreview_NamesNoFiles(bool previewOnly, string expected)
    {
        var partly = new FileReport { Status = FileStatus.Cancelled, Parts = [PlannedPart(1)] };
        var notStarted = new FileReport { Status = FileStatus.Cancelled, NeverBegun = true };
        var result = new BatchResult { Files = [partly, notStarted, notStarted], Cancelled = 3, WasCancelled = true };

        Assert.Equal(expected, RunSizeNotices.StoppedNotice(result, previewOnly));
    }

    [Fact]
    public void FileCountLine_CountsPlannedFilesSongsAndParts()
    {
        var preview = new BatchResult { Files = [Song(PlannedPart(2), PlannedPart(2)), Song(PlannedPart(2))] };

        Assert.Equal(6, RunSizeNotices.CountFilesToWrite(preview));
        Assert.Equal("Process will write 6 files (2 songs, 3 parts).", RunSizeNotices.FileCountLine(preview));
    }

    [Fact]
    public void FileCountLine_LeavesOutSkippedNamesFailedSongsAndLeftOutCopies()
    {
        var skippedName = new PartReport { Status = FileStatus.Skipped, Outputs = ["old.gp (exists, skipped)"] };
        var copy = new PartReport { Status = FileStatus.Skipped };
        var failedSong = new FileReport { Status = FileStatus.Failed, Parts = [PlannedPart(2)] };
        var preview = new BatchResult { Files = [Song(PlannedPart(1), skippedName, copy), failedSong] };

        Assert.Equal("Process will write 1 file (1 song, 1 part).", RunSizeNotices.FileCountLine(preview));
    }

    [Fact]
    public void FileCountLine_CountsAPlannedSongPdf()
    {
        var song = Song(PlannedPart(2));
        song.SongSheet = Path.Combine(Folder, "song - sheets.pdf");

        Assert.Equal("Process will write 3 files (1 song, 1 part).", RunSizeNotices.FileCountLine(new BatchResult { Files = [song] }));
    }

    [Fact]
    public void FileCountLine_OfASongPdfAlone_NamesNoParts()
    {
        var existing = new PartReport { Status = FileStatus.Skipped, Reason = PartWriter.ExistsReason, Outputs = ["old.gp (exists, skipped)"] };
        var song = Song(existing);
        song.SongSheet = Path.Combine(Folder, "song - sheets.pdf");

        Assert.Equal("Process will write 1 file (1 song).", RunSizeNotices.FileCountLine(new BatchResult { Files = [song] }));
    }

    [Fact]
    public void FileCountLine_LeavesOutTheSongPdfOfASongWithOnlyLeftOutCopies()
    {
        var song = Song(new PartReport { Status = FileStatus.Skipped, Reason = "Same music as a.gp." });
        song.SongSheet = Path.Combine(Folder, "song - sheets.pdf");

        Assert.Equal("", RunSizeNotices.FileCountLine(new BatchResult { Files = [song] }));
    }

    [Fact]
    public void FileCountLine_IsEmptyWhenNothingWillBeWritten() =>
        Assert.Equal("", RunSizeNotices.FileCountLine(new BatchResult { Files = [Song()] }));

    [Fact]
    public void FileCountLine_UsesThousandsSeparators()
    {
        var preview = new BatchResult { Files = [Song(PlannedPart(3180))] };

        Assert.Equal("Process will write 3,180 files (1 song, 1 part).", RunSizeNotices.FileCountLine(preview));
        Assert.True(RunSizeNotices.CountFilesToWrite(preview) > RunSizeNotices.AskAboveFiles);
        Assert.Equal($"This will write 3,180 files into {Folder}.{Environment.NewLine}{Environment.NewLine}Continue?", RunSizeNotices.AskText(3180, Folder));
    }

    [Fact]
    public void FileCountLine_InTheDemoCountsOnlyTheFirstSongsByNameAndSaysAbout()
    {
        // The first song by name was filtered out, and the Preview marked the last one as past the limit: it keeps its parts, skipped.
        var filtered = new FileReport { RelativePath = SongNames[1], Status = FileStatus.Skipped };
        var planned = new[] { SongNames[2], SongNames[0] }.Select(name => { var song = Song(PlannedPart(2)); song.RelativePath = name; return song; }).ToList();
        var marked = Song(new PartReport { Status = FileStatus.Skipped, Reason = BatchProcessor.OverTheLimitReason(2) });
        marked.RelativePath = "d.gp";
        marked.Status = FileStatus.Skipped;
        var preview = new BatchResult { Files = [filtered, .. planned, marked] };

        Assert.Equal(4, RunSizeNotices.CountFilesToWrite(preview));
        Assert.Equal("Process will write about 4 files (2 songs, 2 parts).", RunSizeNotices.FileCountLine(preview, isDemo: true));
        Assert.Equal("Process will write 4 files (2 songs, 2 parts).", RunSizeNotices.FileCountLine(preview));
    }

    [Fact]
    public void MidRunTexts_SayHowManyFilesWereWritten()
    {
        Assert.Equal($"This run has written 2,000 files and would write more into {Folder}.{Environment.NewLine}{Environment.NewLine}Continue?",
            RunSizeNotices.MidRunAskText(2000, Folder));
        Assert.Equal("You stopped the run before it wrote more files: 1,999 files were written, the rest was not.", RunSizeNotices.StoppedLine(1999));
    }

    [Fact]
    public void HeldNoteLine_SumsTheCutsOfEverySong()
    {
        var first = Song();
        first.Warnings.Add($"48 {BeatChunker.LeftOutCutsText}");
        var second = Song();
        second.Warnings.Add($"Guitars: 2 {BeatChunker.LeftOutCutsText}");
        second.Warnings.Add("Something else.");
        var result = new BatchResult { Files = [first, second, Song()] };

        Assert.Equal("Held notes inside a bar are not cut: 50 cuts in 2 songs were left out, so those parts are longer than the beats you asked for.",
            RunSizeNotices.HeldNoteLine(result));
        Assert.Equal("", RunSizeNotices.HeldNoteLine(new BatchResult { Files = [Song()] }));
    }

    [Fact]
    public void HeldNoteLine_ReadsACountWithAComma()
    {
        var song = Song();
        song.Warnings.Add($"1,162 {BeatChunker.LeftOutCutsText}");

        Assert.StartsWith("Held notes inside a bar are not cut: 1,162 cuts in 1 song were left out", RunSizeNotices.HeldNoteLine(new BatchResult { Files = [song] }));
    }

    [Theory]
    [InlineData(true, false, 2)]
    [InlineData(true, true, 0)]
    [InlineData(false, false, 0)]
    public void PreviewedFiles_CountOnlyForAPreviewThatFinished(bool previewOnly, bool wasStopped, int expected)
    {
        var result = new BatchResult { Files = [Song(PlannedPart(2))], WasCancelled = wasStopped };

        Assert.Equal(expected, RunSizeNotices.PreviewedFiles(result, previewOnly));
    }
}
