using System.IO.Compression;
using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.Tests.Batch;

public sealed class SongMemoryBudgetTests : IDisposable
{
    private const long Megabyte = 1024 * 1024;
    private readonly TempFolder temp = new("song-budget");

    private string folder => temp.Path;

    public void Dispose() => temp.Dispose();

    private string MakeZip(string name, int gpifBytes, int audioBytes)
    {
        string path = Path.Combine(folder, name);
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        using (var gpif = archive.CreateEntry("Content/score.gpif").Open())
        {
            gpif.Write(new byte[gpifBytes]);
        }

        using var audio = archive.CreateEntry("Content/Assets/audio.mp3").Open();
        audio.Write(new byte[audioBytes]);
        return path;
    }

    [Fact]
    public void WeightOf_ZipSong_GrowsWithTheUnpackedXmlOnly()
    {
        string small = MakeZip("small.gp", 1000, 0);
        string big = MakeZip("big.gp", (int)(10 * Megabyte), (int)(50 * Megabyte));

        long smallWeight = SongMemoryBudget.WeightOf(small);
        long bigWeight = SongMemoryBudget.WeightOf(big);

        Assert.True(bigWeight > 350 * Megabyte, $"10 MB of XML weighs {bigWeight}");
        Assert.True(bigWeight < 450 * Megabyte, "the 50 MB of audio does not count");
        Assert.True(smallWeight < 10 * Megabyte);
    }

    [Fact]
    public void WeightOf_OldBinarySong_CountsTheXmlItIsWrittenAs()
    {
        string path = Path.Combine(folder, "old.gp5");
        File.WriteAllBytes(path, new byte[100 * 1024]);

        // 100 KB of old binary song is written as about 5 MB of XML.
        Assert.InRange(SongMemoryBudget.WeightOf(path), 150 * Megabyte, 250 * Megabyte);
    }

    [Fact]
    public void WeightOf_MissingFile_IsTheBaseWeight()
    {
        long weight = SongMemoryBudget.WeightOf(Path.Combine(folder, "gone.gp"));

        Assert.InRange(weight, 1, 16 * Megabyte);
    }

    private static async Task<bool> FinishesWithin(Task task, int milliseconds) =>
        await Task.WhenAny(task, Task.Delay(milliseconds)) == task;

    [Fact]
    public async Task Enter_WaitsUntilTheSongsRunningLeave()
    {
        var budget = new SongMemoryBudget(100 * Megabyte);
        budget.Enter(70 * Megabyte, CancellationToken.None);

        var second = Task.Run(() => budget.Enter(70 * Megabyte, CancellationToken.None));

        Assert.False(await FinishesWithin(second, 400), "the second song fits only after the first one left");
        budget.Leave(70 * Megabyte);
        Assert.True(await FinishesWithin(second, 5000));
    }

    [Fact]
    public async Task Enter_SongsThatFitTogetherDoNotWait()
    {
        var budget = new SongMemoryBudget(100 * Megabyte);
        budget.Enter(40 * Megabyte, CancellationToken.None);

        var second = Task.Run(() => budget.Enter(40 * Megabyte, CancellationToken.None));

        Assert.True(await FinishesWithin(second, 5000));
    }

    [Fact]
    public async Task Enter_SongBiggerThanTheBudgetRunsWhenAlone()
    {
        var budget = new SongMemoryBudget(100 * Megabyte);

        var alone = Task.Run(() => budget.Enter(900 * Megabyte, CancellationToken.None));

        Assert.True(await FinishesWithin(alone, 5000));
    }

    [Fact]
    public async Task Enter_StopsWaitingWhenTheRunIsStopped()
    {
        var budget = new SongMemoryBudget(100 * Megabyte);
        budget.Enter(90 * Megabyte, CancellationToken.None);
        using var source = new CancellationTokenSource();

        var waiting = Task.Run(() => budget.Enter(90 * Megabyte, source.Token));
        source.Cancel();

        Assert.True(await FinishesWithin(waiting, 5000));
    }
}
