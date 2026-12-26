using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Watching;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The results of an earlier run inside the songs folder are not read as songs; the person's own songs there still are.</summary>
public sealed class EarlierResultsTests : IDisposable
{
    private readonly TempFolder temp = new("earlier-results");
    private readonly string results;

    public EarlierResultsTests()
    {
        results = Path.Combine(temp.Path, "Metallica - ScoreShaper");
        string report = Path.Combine(results, "_reports", "2026-12-01_10-00-00");
        Directory.CreateDirectory(report);
        File.WriteAllText(Path.Combine(report, "report.csv"),
            "Song,New files,Bars\r\nOne.gp,Sub\\One 1.gp | Two 1.gp,1-4\r\nTwo.gp,\"Two 2.gp | Gone.gp (exists, skipped)\",1-4\r\n");
        File.WriteAllText(Path.Combine(report, "log.txt"), "x");
        foreach (string name in new[] { "Sub/One 1.gp", "Two 1.gp", "Two 2.gp", "Own.gp", "Gone.gp", "MIDI for dragging/Drag.gp" })
        {
            string path = Path.Combine(results, name.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "x");
        }
    }

    public void Dispose() => temp.Dispose();

    private List<string> Found(string songsFolder, SkippedFiles? skipped = null) =>
        SourceScanner.Scan(new InputSettings { InputFolder = songsFolder }, Path.Combine(temp.Path, "out"), skipped: skipped)
            .Select(file => Path.GetFileName(file))
            .ToList();

    [Fact]
    public void Scan_LeavesOutTheFilesAReportNames_AndSaysHowMany()
    {
        var skipped = new SkippedFiles();

        List<string> found = Found(temp.Path, skipped);

        Assert.Equal(["Gone.gp", "Own.gp"], found);
        Assert.Equal("Left out: 3 files made by ScoreShaper.", skipped.Describe());
    }

    [Fact]
    public void Scan_TheResultsFolderItselfIsReadWhole()
    {
        Assert.Contains("Two 1.gp", Found(results));
        Assert.Contains("One 1.gp", Found(results));
    }

    [Fact]
    public void Watch_UsesTheSameRule()
    {
        var input = new InputSettings { InputFolder = temp.Path };
        using var watcher = new FolderWatcher(input, Path.Combine(temp.Path, "out"), _ => { });

        Assert.False(watcher.IsSongFile(Path.Combine(results, "Two 1.gp")));
        Assert.False(watcher.IsSongFile(Path.Combine(results, "Sub", "One 1.gp")));
        Assert.False(watcher.IsSongFile(Path.Combine(results, "MIDI for dragging", "Drag.gp")));
        Assert.True(watcher.IsSongFile(Path.Combine(results, "Own.gp")));
    }
}
