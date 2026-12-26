using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>The merge of "Move chosen songs" with the run before it.</summary>
[Collection(AlphaTabCollection.Name)]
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

    [Theory]
    [InlineData(nameof(FileStatus.Success), false)]
    [InlineData(nameof(FileStatus.Cancelled), true)]
    [InlineData(nameof(FileStatus.Failed), true)]
    public void KeepsWaitingRow_ForASongTheSecondPassDidNotMove(string status, bool isKept)
    {
        List<FileReport> files = [new FileReport { RelativePath = "a.gp", Status = Enum.Parse<FileStatus>(status) }];

        Assert.Equal(isKept, SecondPass.KeepsWaitingRow("a.gp", files));
    }

    [Fact]
    public void KeepsWaitingRow_NotForASongThatHasANewRow()
    {
        List<FileReport> files = [new FileReport { RelativePath = "a.gp", Status = FileStatus.Skipped, NeedsKeyChoice = true }];

        Assert.False(SecondPass.KeepsWaitingRow("a.gp", files));
    }

    [Fact]
    public async Task KeepsWaitingRow_ForTheSongsTheDemoLimitLeftOut()
    {
        using var temp = new TempFolder("secondpasslimit");
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = Path.Combine(temp.Path, "in");
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(settings.Input.InputFolder);
        string[] names = [.. Enumerable.Range(0, 12).Select(index => $"song{index:00}.gp")];
        for (int index = 0; index < names.Length; index++)
        {
            File.WriteAllBytes(Path.Combine(settings.Input.InputFolder, names[index]), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(index, 1, 2)));
        }

        var result = await new BatchProcessor(songLimit: 10).RunAsync(settings, false, null, CancellationToken.None, names);

        Assert.Equal(10, result.Successful);
        Assert.Equal(2, names.Count(name => SecondPass.KeepsWaitingRow(name, result.Files)));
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
