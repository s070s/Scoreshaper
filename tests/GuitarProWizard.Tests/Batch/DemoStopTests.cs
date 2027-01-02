using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>A stopped run of the Demo names the songs past its limit like a finished one.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class DemoStopTests
{
    private sealed class StopAtSong(int song, CancellationTokenSource stop) : IProgress<BatchProgress>
    {
        private int finished;

        public void Report(BatchProgress value)
        {
            if (value.FinishedFile != null && ++finished == song)
            {
                stop.Cancel();
            }
        }
    }

    [Theory]
    [InlineData(false, 1, 1, 0)]
    [InlineData(true, 2, 1, 1)]
    public async Task AStoppedSong_KeepsItsPlaceInTheLimit(bool firstIsDamaged, int stopAfter, int saved, int failed)
    {
        using var temp = new TempFolder("demostop");
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        for (int index = 0; index < 6; index++)
        {
            string path = Path.Combine(input, $"g{index}.gp");
            File.WriteAllBytes(path, TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(index, 1, 2, 3)));
        }

        if (firstIsDamaged)
        {
            File.WriteAllText(Path.Combine(input, "g0.gp"), "not a guitar pro file");
        }

        var settings = BuiltInPresets.Create("Every 4 bars");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        settings.Run.ParallelFiles = false;
        using var stop = new CancellationTokenSource();

        var result = await new BatchProcessor(demoSongs: new DemoSongCount(temp.Path, isDemo: true, places: 2)).RunAsync(settings, false, new StopAtSong(stopAfter, stop), stop.Token);

        int Count(FileStatus status) => result.Files.Count(file => file.Status == status);
        Assert.Equal(saved, Count(FileStatus.Success));
        Assert.Equal(failed, Count(FileStatus.Failed));
        Assert.Equal(1, Count(FileStatus.Cancelled));
        Assert.Equal(6 - saved - failed - 1, result.Files.Count(file => file.Reason.StartsWith(BatchProcessor.OverTheLimitStart, StringComparison.Ordinal)));
        Assert.Contains(result.Notices, notice => notice.StartsWith("Demo version", StringComparison.Ordinal));
    }
}
