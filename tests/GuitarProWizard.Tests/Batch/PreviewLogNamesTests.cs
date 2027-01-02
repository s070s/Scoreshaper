using System.Diagnostics;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>A Preview writes no log.txt, so none of its sentences names it.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class PreviewLogNamesTests : IDisposable
{
    private const int Copies = 101;
    private const int BrokenFolders = 4;

    private readonly TempFolder temp = new("previewlog");
    private readonly List<string> links = [];
    private readonly string input;

    public PreviewLogNamesTests()
    {
        input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        string song = Path.Combine(input, "A.gp");
        File.WriteAllBytes(song, TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 3)));
        foreach (int number in Enumerable.Range(1, Copies))
        {
            File.Copy(song, Path.Combine(input, $"A copy {number}.gp"));
        }

        foreach (int number in Enumerable.Range(1, BrokenFolders))
        {
            AddFolderThatCannotBeOpened($"broken{number}");
        }
    }

    public void Dispose()
    {
        // Each link goes by itself first, so that deleting the folder can never follow one.
        links.ForEach(Directory.Delete);
        temp.Dispose();
    }

    // A junction whose folder is deleted is still listed as a folder, but cannot be opened.
    private void AddFolderThatCannotBeOpened(string name)
    {
        string target = Directory.CreateDirectory(Path.Combine(temp.Path, name)).FullName;
        string link = Path.Combine(input, name);
        var start = new ProcessStartInfo("cmd.exe") { CreateNoWindow = true, UseShellExecute = false };
        foreach (string argument in (string[])["/c", "mklink", "/J", link, target])
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
        links.Add(link);
        Directory.Delete(target);
    }

    private sealed class LogLines : IProgress<BatchProgress>
    {
        public List<string> Lines { get; } = [];

        public void Report(BatchProgress value)
        {
            if (value.LogLine is { } line)
            {
                lock (Lines)
                {
                    Lines.Add(line);
                }
            }
        }
    }

    private async Task<List<string>> SentencesOfARun(bool previewOnly)
    {
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        settings.Library.ExactCopies = CopyMode.Skip;
        var log = new LogLines();
        var result = await new BatchProcessor().RunAsync(settings, previewOnly, log, CancellationToken.None);
        return [.. log.Lines, .. result.Notices];
    }

    [Fact]
    public async Task APreview_NamesNoLogTxt_AndTheLogWindowNamesEveryFolder()
    {
        var sentences = await SentencesOfARun(previewOnly: true);

        Assert.DoesNotContain(sentences, sentence => sentence.Contains("log.txt", StringComparison.Ordinal));
        Assert.Contains("…and 1 more song skipped (the Skipped view lists them all).", sentences);
        Assert.Contains(sentences, sentence => sentence.Contains(" and 1 more (see Log).", StringComparison.Ordinal));
        Assert.Equal(BrokenFolders, sentences.Count(sentence => sentence.StartsWith("Could not open folder ", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Process_PastTheDemoLimit_PointsToTheSkippedView_NotToLogTxt()
    {
        string songs = Directory.CreateDirectory(Path.Combine(temp.Path, "different")).FullName;
        foreach (int number in Enumerable.Range(0, Copies + 1))
        {
            File.WriteAllBytes(Path.Combine(songs, $"{number:000}.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(number % 12, number / 12)));
        }

        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = songs;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "demo");
        var log = new LogLines();

        await new BatchProcessor(demoSongs: new DemoSongCount(temp.Path, isDemo: true, places: 1)).RunAsync(settings, false, log, CancellationToken.None);

        Assert.DoesNotContain(log.Lines, line => line.Contains("log.txt", StringComparison.Ordinal));
        Assert.Contains("…and 1 more song skipped (the Skipped view lists them all).", log.Lines);
    }

    [Fact]
    public async Task Process_StillNamesLogTxt()
    {
        var sentences = await SentencesOfARun(previewOnly: false);

        Assert.Contains("…and 1 more song skipped (see log.txt).", sentences);
        Assert.Contains(sentences, sentence => sentence.Contains(" and more (see log.txt).", StringComparison.Ordinal));
    }
}
