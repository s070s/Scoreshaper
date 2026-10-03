using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Batch;

public sealed class BatchProcessorTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "gpw-batch-" + Guid.NewGuid().ToString("N"));
    private readonly string input;
    private readonly string output;

    public BatchProcessorTests()
    {
        input = Path.Combine(root, "in");
        output = Path.Combine(root, "out");
        Directory.CreateDirectory(Path.Combine(input, "sub"));
        var frets = Enumerable.Range(0, 24).Select(bar => bar % 6).ToArray();
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(frets)));
        File.WriteAllBytes(Path.Combine(input, "sub", "other.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 3, 5, 7, 8)));
        File.WriteAllText(Path.Combine(input, "broken.gp5"), "not a guitar pro file");
        File.WriteAllText(Path.Combine(input, "~$temp.gp"), "office temp");
    }

    public void Dispose() => Directory.Delete(root, true);

    private WizardSettings SettingsFor(string preset)
    {
        var settings = BuiltInPresets.Create(preset);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        return settings;
    }

    [Fact]
    public void Scanner_SkipsTempFilesAndOutputFolder()
    {
        var settings = SettingsFor("Every 8 bars");
        settings.Output.OutputFolder = Path.Combine(input, "out");
        Directory.CreateDirectory(settings.Output.OutputFolder);
        File.WriteAllText(Path.Combine(settings.Output.OutputFolder, "x.gp"), "x");

        var files = SourceScanner.Scan(settings.Input, settings.Output.OutputFolder);

        Assert.Equal(3, files.Count);
        Assert.DoesNotContain(files, file => file.Contains("~$"));
    }

    [Fact]
    public async Task Process_BadFileDoesNotStopBatch_AndWritesReport()
    {
        var result = await new BatchProcessor().RunAsync(SettingsFor("Every 8 bars"), false, null, CancellationToken.None);

        Assert.Equal(1, result.Failed);
        Assert.Equal(2, result.Successful);
        var broken = result.Files.Single(file => file.RelativePath == "broken.gp5");
        Assert.StartsWith("Could not read this file", broken.Reason);
        string csv = File.ReadAllText(Path.Combine(result.ReportFolder, ReportWriter.ReportFileName));
        Assert.Contains("song.gp", csv);
        Assert.Contains("\"1-8\"", csv);
        Assert.True(File.Exists(Path.Combine(result.ReportFolder, ReportWriter.LogFileName)));
        Assert.True(File.Exists(Path.Combine(output, "song", "song - 01 - Section A.gp")) ||
            Directory.GetFiles(Path.Combine(output, "song"), "*.gp").Length == 3);
        Assert.Equal(3, Directory.GetFiles(Path.Combine(output, "song"), "*.mid").Length);
    }

    [Fact]
    public async Task Process_SkipsExistingFilesOnSecondRun()
    {
        var settings = SettingsFor("Every 8 bars");
        await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var second = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        Assert.Equal(2, second.Skipped);
    }

    [Fact]
    public async Task Preview_WritesNothing()
    {
        var result = await new BatchProcessor().RunAsync(SettingsFor(BuiltInPresets.DefaultPresetName), true, null, CancellationToken.None);

        Assert.False(Directory.Exists(output));
        var song = result.Files.Single(file => file.RelativePath == "song.gp");
        Assert.True(song.Parts.Count > 0, song.Status + ": " + song.Reason);
    }

    [Fact]
    public async Task Cancel_StopsBeforeFiles()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var result = await new BatchProcessor().RunAsync(SettingsFor("Every 8 bars"), false, null, cancellation.Token);

        Assert.True(result.WasCancelled);
        Assert.Equal(3, result.Cancelled);
    }

    [Fact]
    public async Task DefaultPreset_RemovesDuplicates()
    {
        var result = await new BatchProcessor().RunAsync(SettingsFor(BuiltInPresets.DefaultPresetName), false, null, CancellationToken.None);

        var song = result.Files.Single(file => file.RelativePath == "song.gp");
        Assert.Equal(FileStatus.Success, song.Status);
        int writtenBars = song.Parts.Where(part => part.Status == FileStatus.Success).Sum(part => CountBars(part.OriginalBars));
        Assert.True(writtenBars < 24);
    }

    [Fact]
    public async Task WholeSongToMidi_WritesOneMidiPerSong()
    {
        var result = await new BatchProcessor().RunAsync(SettingsFor("Whole song → MIDI"), false, null, CancellationToken.None);

        Assert.Equal(2, result.Successful);
        Assert.Single(Directory.GetFiles(Path.Combine(output, "song"), "*.mid"));
        Assert.Empty(Directory.GetFiles(Path.Combine(output, "song"), "*.gp"));
    }

    private static int CountBars(string ranges)
    {
        int total = 0;
        foreach (string range in ranges.Split(", ", StringSplitOptions.RemoveEmptyEntries))
        {
            var ends = range.Split('-').Select(int.Parse).ToArray();
            total += ends.Length == 1 ? 1 : ends[1] - ends[0] + 1;
        }

        return total;
    }
}
