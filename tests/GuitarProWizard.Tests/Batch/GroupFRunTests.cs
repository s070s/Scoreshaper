using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Watching;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

[Collection(AlphaTabCollection.Name)]
public class GroupFRunTests
{
    [Fact]
    public void ACatalogueRun_SpeaksOfTheCatalogueAndNotOfFiles()
    {
        Assert.Equal("Making the catalogue: song 3 of 40", RunInfoTexts.MakingLine(false, 2, 40, 2, null, true));
        Assert.Equal("Stopping after the current song…", RunInfoTexts.StoppingText(true));
        Assert.Equal("Stopping after the current part…", RunInfoTexts.StoppingText(false));
        Assert.Equal("Stop after the song being read; the catalogue is made of the songs read so far.", RunInfoTexts.StopRunHint(true, false));
        Assert.Equal("Stop after the part being written and stop watching; files already written stay.", RunInfoTexts.StopRunHint(false, true));
        Assert.Equal("40 songs in the catalogue", ResultWords.SongsInCatalogue(40, 40));
        Assert.Equal("15 of 40 songs in the catalogue, 3 skipped", ResultWords.SongsInCatalogue(15, 40, 3));
        Assert.Equal("This is the plan. Nothing was written. Press Process to make the catalogue.", RunSizeNotices.PlanNotice(false, true));
    }

    [Theory]
    [InlineData("C/Am", "7", ", key C/Am, level 7")]
    [InlineData("", "", "")]
    [InlineData("E/C#m → C/Am", "", ", key E/C#m, now C/Am")]
    [InlineData("C/Am | G/Em", "3", ", key unclear, level 3")]
    [InlineData("(key unclear)", "", ", key unclear")]
    public void ASongRow_SaysItsKeyAndLevel(string key, string level, string expected) =>
        Assert.Equal(expected, SpokenRows.KeyAndLevel(key, level));

    [Theory]
    [InlineData("Breakdown", "bars 37-44", "Done", "Song.gp, Breakdown, bars 37-44, Done")]
    [InlineData("", "bars 1-8", "Failed", "Song.gp, bars 1-8, Failed")]
    [InlineData("", "", "Done", "Song.gp, Done")]
    public void APartRow_SaysItsSectionAndBars(string section, string bars, string status, string expected) =>
        Assert.Equal(expected, SpokenRows.Part("Song.gp", section, bars, status));

    [Fact]
    public async Task ARunStoppedAsWindowsRestarts_StillWritesItsReport()
    {
        using var temp = new TempFolder("shutdown");
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = Path.Combine(temp.Path, "in");
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(settings.Input.InputFolder);
        byte[] song = TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex("\\track \"Guitar\" :4 1.6 1.6 1.6 1.6 |"));
        foreach (string name in new[] { "a.gp", "b.gp", "c.gp", "d.gp", "e.gp", "f.gp" })
        {
            File.WriteAllBytes(Path.Combine(settings.Input.InputFolder, name), song);
        }

        using var stop = new CancellationTokenSource();
        var run = Task.Run(() => new BatchProcessor().RunAsync(settings, false, new StopAtOnce(stop), stop.Token), CancellationToken.None);

        bool ended = ShutdownWait.ForRun(run, TimeSpan.FromSeconds(60));

        Assert.True(ended);
        var result = await run;
        Assert.True(result.WasCancelled);
        Assert.True(File.Exists(Path.Combine(result.ReportFolder, "report.csv")));
        Assert.True(File.Exists(Path.Combine(result.ReportFolder, "log.txt")));
    }

    [Fact]
    public void TheShutdownWait_GivesUpAfterItsLimit_AndNeedsNoRun()
    {
        var never = new TaskCompletionSource();

        Assert.False(ShutdownWait.ForRun(never.Task, TimeSpan.FromMilliseconds(50)));
        Assert.True(ShutdownWait.ForRun(null, TimeSpan.Zero));
        Assert.True(ShutdownWait.ForRun(Task.FromException(new IOException("no")), TimeSpan.Zero));
    }

    private sealed class StopAtOnce(CancellationTokenSource stop) : IProgress<BatchProgress>
    {
        public void Report(BatchProgress value)
        {
            // The first song is done: a stop before that ends the run while it still looks for songs, with nothing to report.
            if (value.FilesDone > 0)
            {
                stop.Cancel();
            }
        }
    }
}
