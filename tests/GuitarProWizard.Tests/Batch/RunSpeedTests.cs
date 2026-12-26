using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>Which runs tell how fast this PC is, and the clock their time is taken from.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class RunSpeedTests : IDisposable
{
    private readonly TempFolder temp = new("runspeed");
    private readonly string input;
    private readonly string[] names = ["a.gp", "b.gp", "c.gp"];

    public RunSpeedTests()
    {
        input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        for (int index = 0; index < names.Length; index++)
        {
            File.WriteAllBytes(Path.Combine(input, names[index]), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(index, 1, 2)));
        }
    }

    public void Dispose() => temp.Dispose();

    private Task<BatchResult> RunAsync(double seconds, IReadOnlyCollection<string>? onlyFiles = null)
    {
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        settings.Output.IfFileExists = ExistingFileMode.Skip;
        return new BatchProcessor(() => TimeSpan.FromSeconds(seconds))
            .RunAsync(settings, false, null, CancellationToken.None, onlyFiles);
    }

    [Theory]
    [InlineData(0.8)]
    [InlineData(40.0)]
    public async Task WholeFolderRun_GivesASpeedOverItsWholeTime(double seconds)
    {
        var result = await RunAsync(seconds);

        Assert.Equal(TimeSpan.FromSeconds(seconds), result.Elapsed);
        long work = names.Sum(name => new FileInfo(Path.Combine(input, name)).Length);
        Assert.Equal(work / seconds, result.WorkPerSecond!.Value, 3);
    }

    [Fact]
    public async Task RunWithOneFailedSong_StillGivesASpeed()
    {
        File.WriteAllText(Path.Combine(input, "broken.gp5"), "not a guitar pro file");

        var result = await RunAsync(2);

        Assert.Equal(1, result.Failed);
        Assert.NotNull(result.WorkPerSecond);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task RunOfAListOfSongs_GivesNoSpeed(int count)
    {
        var result = await RunAsync(2, names[..count]);

        Assert.Equal(count, result.Successful);
        Assert.Null(result.WorkPerSecond);
    }

    [Fact]
    public async Task RunThatSkipsNearlyAllSongs_GivesNoSpeed()
    {
        await RunAsync(2);

        var again = await RunAsync(2);

        Assert.Equal(names.Length, again.Skipped);
        Assert.Null(again.WorkPerSecond);
    }

    [Fact]
    public void TheRunTakesItsTimeFromTheClockThatStandsStillDuringSleep()
    {
        string source = AppSource.File("..", "GuitarProWizard.Core", "Batch", "BatchProcessor.cs");

        Assert.Contains("AwakeClock", source);
        Assert.DoesNotContain("Stopwatch", source);
    }

    [Fact]
    public void AwakeClock_GoesForward()
    {
        var clock = new AwakeClock();
        var first = clock.Elapsed;
        Thread.Sleep(100);

        Assert.True(clock.Elapsed > first);
    }
}
