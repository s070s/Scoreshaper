using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Tests.Batch;

public sealed class RunSizeNoticesTests
{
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
    public void HeldNoteLine_SumsTheCutsOfEverySong()
    {
        var first = Song();
        first.Warnings.Add($"48 {BeatChunker.LeftOutCutsText}");
        var second = Song();
        second.Warnings.Add($"Guitars: 2 {BeatChunker.LeftOutCutsText}");
        second.Warnings.Add("Something else.");
        var result = new BatchResult { Files = [first, second, Song()] };

        Assert.Equal("Held notes are never cut: 50 cuts in 2 songs were left out, so those parts are longer than the beats you asked for.",
            RunSizeNotices.HeldNoteLine(result));
        Assert.Equal("", RunSizeNotices.HeldNoteLine(new BatchResult { Files = [Song()] }));
    }
}
