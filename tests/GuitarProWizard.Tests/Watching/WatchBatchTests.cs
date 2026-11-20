using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Watching;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Watching;

/// <summary>Batches started by the watch folder: a changed song writes its files again, one report folder for the session.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class WatchBatchTests : IDisposable
{
    private const string FirstTab = "\\title \"Scale\" . :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |";
    private const string ChangedTab = "\\title \"Scale\" . :4 7.6 10.6 7.5 9.5 | 7.4 9.4 7.3 r |";
    private const string OtherTab = "\\title \"Riff\" . :4 0.6 2.6 3.6 5.6 |";

    private readonly TempFolder temp = new("watch-batch");
    private readonly string input;
    private readonly string output;

    public WatchBatchTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
    }

    public void Dispose() => temp.Dispose();

    private void WriteSong(string name, string alphaTex) =>
        File.WriteAllBytes(Path.Combine(input, name), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(alphaTex)));

    private WizardSettings Settings()
    {
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        return settings;
    }

    private WizardSettings WatchSettings()
    {
        var settings = Settings();
        WatchBatch.Apply(settings);
        return settings;
    }

    private static Task<BatchResult> Run(WizardSettings settings, IReadOnlyCollection<string>? onlyFiles = null, WatchSession? session = null) =>
        new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None, onlyFiles, session);

    private string[] SavedSongs() =>
        Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories)
            .Where(path => !path.Contains(ReportWriter.ReportsFolderName)).Order().ToArray();

    [Fact]
    public async Task WatchBatch_ChangedSong_ReplacesItsOwnFilesAndLeavesOtherSongsAlone()
    {
        WriteSong("Scale.gp", FirstTab);
        WriteSong("Riff.gp", OtherTab);
        await Run(Settings());
        string scalePath = SavedSongs().Single(path => path.Contains("Scale"));
        string riffPath = SavedSongs().Single(path => path.Contains("Riff"));
        byte[] scaleBefore = File.ReadAllBytes(scalePath);
        byte[] riffBefore = File.ReadAllBytes(riffPath);

        WriteSong("Scale.gp", ChangedTab);
        var result = await Run(WatchSettings(), ["Scale.gp"]);

        var song = result.Files.Single();
        Assert.Equal(FileStatus.Success, song.Status);
        Assert.True(song.ReplacedFiles);
        Assert.NotEqual(scaleBefore, File.ReadAllBytes(scalePath));
        Assert.Equal(riffBefore, File.ReadAllBytes(riffPath));
        Assert.Equal(2, SavedSongs().Length);
    }

    [Fact]
    public async Task WatchBatch_NewSong_IsWrittenAndNotCalledReplaced()
    {
        WriteSong("Scale.gp", FirstTab);

        var result = await Run(WatchSettings());

        Assert.Equal(FileStatus.Success, result.Files.Single().Status);
        Assert.False(result.Files.Single().ReplacedFiles);
    }

    [Fact]
    public async Task NormalRun_WithSkip_StillSkipsSongsWhoseFilesExist()
    {
        WriteSong("Scale.gp", FirstTab);
        await Run(Settings());
        string scalePath = SavedSongs().Single();
        byte[] before = File.ReadAllBytes(scalePath);

        WriteSong("Scale.gp", ChangedTab);
        var result = await Run(Settings());

        Assert.Equal(FileStatus.Skipped, result.Files.Single().Status);
        Assert.False(result.Files.Single().ReplacedFiles);
        Assert.Equal(before, File.ReadAllBytes(scalePath));
    }

    [Fact]
    public void WatchBatch_ExactCopiesGoToSkipNotTheRecycleBin()
    {
        var settings = Settings();
        settings.Library.ExactCopies = CopyMode.RecycleBin;

        WatchBatch.Apply(settings);

        Assert.Equal(CopyMode.Skip, settings.Library.ExactCopies);
    }

    [Fact]
    public async Task WatchSession_TwoBatches_MakeOneReportFolderWithEverySong()
    {
        var session = new WatchSession();
        WriteSong("Scale.gp", FirstTab);
        var first = await Run(WatchSettings(), ["Scale.gp"], session);
        WriteSong("Riff.gp", OtherTab);
        var second = await Run(WatchSettings(), ["Riff.gp"], session);

        Assert.NotEqual("", first.ReportFolder);
        Assert.Equal(first.ReportFolder, second.ReportFolder);
        Assert.Single(Directory.GetDirectories(Path.Combine(output, ReportWriter.ReportsFolderName)));
        string csv = File.ReadAllText(Path.Combine(second.ReportFolder, ReportWriter.ReportFileName));
        Assert.Contains("Scale.gp", csv);
        Assert.Contains("Riff.gp", csv);
        string log = File.ReadAllText(Path.Combine(second.ReportFolder, ReportWriter.LogFileName));
        Assert.Equal(2, log.Split("Process started").Length - 1);
    }

    [Fact]
    public async Task WatchSession_ChangedSong_HasOneRowInTheReport()
    {
        var session = new WatchSession();
        WriteSong("Scale.gp", FirstTab);
        await Run(WatchSettings(), ["Scale.gp"], session);
        WriteSong("Scale.gp", ChangedTab);
        var second = await Run(WatchSettings(), ["Scale.gp"], session);

        string csv = File.ReadAllText(Path.Combine(second.ReportFolder, ReportWriter.ReportFileName));
        Assert.Equal(1, csv.Split("Scale.gp").Length - 1);
        Assert.Single(session.Files);
    }
}
