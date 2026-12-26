using GuitarProWizard.Core.Batch;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Batch;

/// <summary>"Run again and replace": which songs it makes again, and the number its notice and question name.</summary>
public class ExistingFilesSkipsTests
{
    private static PartReport Existing() => new() { Status = FileStatus.Skipped, Reason = PartWriter.ExistsReason };

    private static FileReport Song(string name, FileStatus status, params PartReport[] parts) =>
        new() { RelativePath = name, Status = status, Parts = [.. parts] };

    [Fact]
    public void Songs_AreOnlyTheOnesWithFilesThatWereAlreadyThere()
    {
        var usersOwn = Song("own.gp", FileStatus.Skipped, Existing());
        usersOwn.KeepsUsersFiles = true;
        var onlyThePdfWasMissing = Song("pdf.gp", FileStatus.Skipped, Existing());
        onlyThePdfWasMissing.SongSheet = Path.Combine(Path.GetTempPath(), "pdf - sheets.pdf");
        FileReport[] files =
        [
            Song("made.gp", FileStatus.Success, new PartReport { Status = FileStatus.Success }),
            Song("failed.gp", FileStatus.Failed),
            Song("copy.gp", FileStatus.Skipped),
            Song("there.gp", FileStatus.Skipped, Existing()),
            Song("half.gp", FileStatus.Success, Existing(), new PartReport { Status = FileStatus.Success }),
            usersOwn,
            onlyThePdfWasMissing,
        ];

        var songs = ExistingFilesSkips.Songs(files);

        Assert.Equal(["there.gp", "half.gp"], songs.Select(file => file.RelativePath));
        Assert.StartsWith("2 songs were skipped in full or in part because their files already exist.", ExistingFilesSkips.Notice(songs));
        Assert.Equal("Make the files of 2 songs again? The ones in the save folder are replaced, also parts you changed. They do not go to the Recycle Bin.",
            ExistingFilesSkips.Question(songs.Count));
    }

    [Fact]
    public void AfterARunOfSomeSongs_TheNoticeCountsTheSameSongsAsTheButton()
    {
        List<FileReport> lastFiles = [Song("a.gp", FileStatus.Skipped, Existing()), Song("b.gp", FileStatus.Skipped, Existing())];
        var result = new BatchResult { Files = [Song("c.gp", FileStatus.Skipped, Existing())] };
        result.AddNotice(ExistingFilesSkips.Notice(result.Files), NoticeAction.RunAgainAndReplace);

        SecondPass.Merge(result, lastFiles);

        string notice = Assert.Single(result.Notices);
        Assert.StartsWith("3 songs were skipped because their files already exist.", notice);
        Assert.Equal(NoticeAction.RunAgainAndReplace, result.ActionOf(notice));
        Assert.Equal(3, ExistingFilesSkips.Songs(result.Files).Count);
    }

    [Fact]
    public void TheButton_AsksWithTheNumberAndRunsOnlyThoseSongs()
    {
        string code = AppSource.File("ViewModels", "MainViewModel.Run.cs");

        Assert.Contains("ExistingFilesSkips.Songs(lastFiles)", code);
        Assert.Contains("Dialogs.Ask(ExistingFilesSkips.Question(songs.Count), \"Replace files\", removesFiles: true)", code);
        Assert.Contains("RunBatchAsync(previewOnly: false, onlyFiles, overwriteExisting: true)", code);
    }
}
