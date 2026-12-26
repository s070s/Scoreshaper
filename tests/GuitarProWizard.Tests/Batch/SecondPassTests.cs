using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.Tests.Batch;

/// <summary>The merge of "Move chosen songs" with the run before it.</summary>
public sealed class SecondPassTests
{
    private static readonly string[] SongNames = ["a.gp", "b.gp", "c.gp", "d.gp"];

    private static FileReport Song(string name, FileStatus partStatus) => new()
    {
        RelativePath = name,
        Status = FileStatus.Success,
        Parts = [new PartReport { Status = partStatus }, new PartReport { Status = partStatus }],
    };

    [Fact]
    public void Merge_AfterAPreview_CountsOnlyTheMovedSongAsMade()
    {
        List<FileReport> preview = [.. SongNames.Select(name => Song(name, FileStatus.Pending))];
        var result = new BatchResult { Files = [Song("b.gp", FileStatus.Success)], Successful = 1 };

        SecondPass.Merge(result, preview);

        Assert.Equal(SongNames, result.Files.Select(file => file.RelativePath));
        Assert.Equal(1, result.Successful);
        int planned = result.Files.Count(SecondPass.IsOnlyPlanned);
        Assert.Equal(3, planned);
        Assert.Equal(2, SecondPass.PartsMade(result, countPlanned: false));
        Assert.Equal("1 song made, 3 songs only planned", SecondPass.CardText(result.Successful, planned));
    }

    [Fact]
    public void Merge_AfterAProcessRun_CountsAllMadeSongs()
    {
        List<FileReport> processed = [Song("a.gp", FileStatus.Success), new FileReport { RelativePath = "b.gp", Status = FileStatus.Success }];
        var result = new BatchResult { Files = [Song("c.gp", FileStatus.Success)], Successful = 1 };

        SecondPass.Merge(result, processed);

        Assert.Equal(3, result.Successful);
        Assert.DoesNotContain(result.Files, SecondPass.IsOnlyPlanned);
    }
}
