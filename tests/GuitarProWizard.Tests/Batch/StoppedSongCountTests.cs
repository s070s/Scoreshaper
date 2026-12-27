using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>A stopped run tells a song that was never begun from one that was begun or partly written.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class StoppedSongCountTests : IDisposable
{
    private readonly TempFolder temp = new("stoppedcount");

    public void Dispose() => temp.Dispose();

    /// <summary>Sixteen bars in which the second eight repeat the first.</summary>
    private FileReport Process(Action<WizardSettings> change, Func<double, bool> stopAt)
    {
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        string frets = string.Join(" | ", Enumerable.Range(0, 16).Select(bar => $"{bar % 8}.6"));
        string song = Path.Combine(input, "song.gp");
        File.WriteAllBytes(song, TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex($"\\title \"S\" . \\track \"Lead\" :1 {frets} |")));
        var settings = BuiltInPresets.Create("Every 8 bars");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        change(settings);
        using var stop = new CancellationTokenSource();
        var processor = new SongProcessor(settings, false, new HashSet<string>());

        return processor.Process(song, "song.gp", fraction =>
        {
            if (stopAt(fraction))
            {
                stop.Cancel();
            }
        }, stop.Token);
    }

    private static List<string> Sentences(FileReport report) =>
        RunSizeNotices.StoppedSongs(new BatchResult { Files = [report], Cancelled = 1, WasCancelled = true }, "written");

    [Fact]
    public void StoppedBeforeTheFirstPartOfABegunSong_IsBegunAndItsPartsKeepTheirBars()
    {
        var report = Process(settings => settings.Duplicates.Mode = DuplicateRemovalMode.Off, _ => true);

        Assert.Equal(["1 song was begun, but nothing was written"], Sentences(report));
        Assert.Equal(["1-8", "9-16"], report.Parts.Select(part => part.OriginalBars));
        Assert.All(report.Parts, part => Assert.NotEqual("", part.Tracks));
    }

    [Fact]
    public void StoppedWhenOnlyRepeatsAreLeft_TheSongIsDone()
    {
        var report = Process(settings => settings.Duplicates.Mode = DuplicateRemovalMode.RepeatedParts, fraction => fraction > 0.5);

        Assert.Equal(FileStatus.Success, report.Status);
        Assert.Equal([FileStatus.Success, FileStatus.Skipped], report.Parts.Select(part => part.Status));
    }

    [Fact]
    public void ASecondStoppedRunOverASongWithExistingParts_CountsItAsPartlyWritten()
    {
        var existing = new PartReport { Status = FileStatus.Skipped, Reason = PartWriter.ExistsReason };
        var stopped = new PartReport { Status = FileStatus.Cancelled };
        var report = new FileReport { Status = FileStatus.Cancelled, Parts = [existing, existing, existing, stopped] };

        Assert.Equal(["1 song is only partly written"], Sentences(report));
    }
}
