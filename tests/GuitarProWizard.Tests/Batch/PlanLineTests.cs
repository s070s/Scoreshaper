using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Batch;

/// <summary>The first sentence of the card after a Preview: it asks for Process only when Process would make a file.</summary>
public sealed class PlanLineTests : IDisposable
{
    private const string NothingToMake = "This is the plan. Process would make no new files; the rows below say why.";
    private const string PressProcess = "This is the plan. Nothing was written. Press Process to make the files.";

    private readonly TempFolder temp = new("planline");

    public void Dispose() => temp.Dispose();

    private static PartReport PlannedPart() => new() { Status = FileStatus.Pending, Outputs = [Path.Combine(Path.GetTempPath(), "part.gp")] };

    private static BatchResult PreviewOf(params FileReport[] songs) => new() { Files = [.. songs] };

    private WizardSettings SettingsFor(string input)
    {
        var settings = BuiltInPresets.Create("Every 8 bars");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        return settings;
    }

    [Theory]
    [InlineData("Failed", "The file is damaged.")]
    [InlineData("Skipped", "Left out by the tempo filter.")]
    [InlineData("Skipped", "Waiting for you to choose the key.")]
    public void APlanWithoutANewFile_DoesNotAskForProcess(string status, string reason)
    {
        var song = new FileReport { Status = Enum.Parse<FileStatus>(status), Reason = reason };

        string line = RunSizeNotices.PlanLine(PreviewOf(song));

        Assert.Equal(NothingToMake, line);
        Assert.False(RunSizeNotices.OffersProcess(line));
    }

    [Fact]
    public void APlanWithOneNewSong_OrOnlyASongPdf_AsksForProcess()
    {
        var newSong = new FileReport { Status = FileStatus.Success, Parts = [PlannedPart()] };
        var there = new PartReport { Status = FileStatus.Skipped, Reason = PartWriter.ExistsReason, Outputs = ["old.gp (exists, skipped)"] };
        var sheetOnly = new FileReport { Status = FileStatus.Success, Parts = [there], SongSheet = Path.Combine(temp.Path, "song - sheets.pdf") };
        var failed = new FileReport { Status = FileStatus.Failed };

        Assert.Equal(PressProcess, RunSizeNotices.PlanLine(PreviewOf(failed, newSong)));
        Assert.Equal(PressProcess, RunSizeNotices.PlanLine(PreviewOf(sheetOnly)));
        Assert.True(RunSizeNotices.OffersProcess(PressProcess));
        Assert.False(RunSizeNotices.OffersProcess(""));
    }

    [Fact]
    public void AStoppedPreviewAndACataloguePreview_KeepTheirOwnSentences()
    {
        var stopped = new BatchResult { Files = [new FileReport { Status = FileStatus.Cancelled }], WasCancelled = true };

        Assert.Equal(RunSizeNotices.PlanNotice(true), RunSizeNotices.PlanLine(stopped));
        Assert.Equal(RunSizeNotices.PlanNotice(false, true), RunSizeNotices.PlanLine(PreviewOf(new FileReport()), isCatalogOnly: true));
    }

    [Fact]
    public async Task APreviewOfSongsWhoseFilesAllExist_DoesNotAskForProcess()
    {
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(1, 2, 3, 4, 5, 6, 7, 8)));
        var settings = SettingsFor(input);
        await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var preview = await new BatchProcessor().RunAsync(settings, true, null, CancellationToken.None);

        Assert.Equal(NothingToMake, RunSizeNotices.PlanLine(preview));
    }

    [Fact]
    public async Task ADemoPreviewWhoseFirstTenSongsAreDamaged_StillAsksForProcess()
    {
        string input = Path.Combine(temp.Path, "damaged-first");
        Directory.CreateDirectory(input);
        for (int index = 0; index < 10; index++)
        {
            File.WriteAllText(Path.Combine(input, $"a{index:00}.gp5"), "not a guitar pro file");
        }

        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(1, 2, 3, 4, 5, 6, 7, 8)));

        var preview = await new BatchProcessor(demoSongs: new DemoSongCount(temp.Path, isDemo: true, places: 10)).RunAsync(SettingsFor(input), true, null, CancellationToken.None);

        Assert.Equal(PressProcess, RunSizeNotices.PlanLine(preview));
    }

    [Fact]
    public void TheCard_TakesItsSentenceAndItsProcessButtonFromThePlan()
    {
        string run = AppSource.File("ViewModels", "MainViewModel.Run.cs");

        Assert.Contains("RunSizeNotices.PlanLine(result, ResultsAreCatalogOnly)", run);
        Assert.Contains("public bool ShowPlanButton => RunSizeNotices.OffersProcess(PlanText);", run);
        Assert.Contains("Visibility=\"{Binding ShowPlanButton, Converter={StaticResource ShowWhenTrue}}\"", AppSource.File("MainWindow.xaml"));
    }
}
