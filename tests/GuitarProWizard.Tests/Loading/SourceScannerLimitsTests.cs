using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The song count on the front page can be stopped, and stops counting at a cap, so a whole drive is never walked to the end.</summary>
public sealed class SourceScannerLimitsTests : IDisposable
{
    private readonly TempFolder temp = new("scanlimits");

    public void Dispose() => temp.Dispose();

    private InputSettings InputWithSongs(int songCount)
    {
        for (int index = 0; index < songCount; index++)
        {
            File.WriteAllText(Path.Combine(temp.Path, $"song {index:000}.mid"), "x");
        }

        return new InputSettings { InputFolder = temp.Path };
    }

    [Fact]
    public void Scan_StopAfterEndsTheListAtThatNumber()
    {
        InputSettings input = InputWithSongs(12);

        List<string> files = SourceScanner.Scan(input, Path.Combine(temp.Path, "out"), stopAfter: 5);

        Assert.Equal(5, files.Count);
    }

    [Fact]
    public void Scan_WithoutALimitFindsEverySong()
    {
        InputSettings input = InputWithSongs(12);

        Assert.Equal(12, SourceScanner.Scan(input, Path.Combine(temp.Path, "out")).Count);
    }

    [Fact]
    public void Scan_ACancelledTokenStopsTheScan()
    {
        InputSettings input = InputWithSongs(3);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        Assert.Throws<OperationCanceledException>(() => SourceScanner.Scan(input, Path.Combine(temp.Path, "out"), cancel: cancel.Token));
    }

    [Fact]
    public void Scan_MacCompanionFilesAreNoSongs_AndAreCountedWithTheHiddenFiles()
    {
        Directory.CreateDirectory(Path.Combine(temp.Path, "__MACOSX"));
        File.WriteAllText(Path.Combine(temp.Path, "Song.gp"), "x");
        File.WriteAllText(Path.Combine(temp.Path, "._Song.gp"), "x");
        File.WriteAllText(Path.Combine(temp.Path, "__MACOSX", "._Song.gp"), "x");
        var skipped = new SkippedFiles();

        List<string> files = SourceScanner.Scan(new InputSettings { InputFolder = temp.Path }, Path.Combine(temp.Path, "out"), skipped: skipped);

        Assert.Equal([Path.Combine(temp.Path, "Song.gp")], files);
        Assert.Equal("Not read: 2 hidden files.", skipped.Describe());
    }
}
