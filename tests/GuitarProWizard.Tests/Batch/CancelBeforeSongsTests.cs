using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Batch;

/// <summary>Cancel works while the folder is read and the exact copies are looked for, and empty files are no copies.</summary>
[Collection(Tracks.AlphaTabCollection.Name)]
public sealed class CancelBeforeSongsTests : IDisposable
{
    private readonly TempFolder temp = new("cancelscan");
    private readonly string input;

    public CancelBeforeSongsTests()
    {
        input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
    }

    public void Dispose() => temp.Dispose();

    /// <summary>Calls back at once (Progress would post later), so a test can stop the run at a known step.</summary>
    private sealed class OnTimeText(string text, Action act) : IProgress<BatchProgress>
    {
        public void Report(BatchProgress value)
        {
            if (value.TimeLeftText == text)
            {
                act();
            }
        }
    }

    private WizardSettings Settings(CopyMode copies)
    {
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        settings.Library.ExactCopies = copies;
        return settings;
    }

    private void AddTwoEqualSongs()
    {
        byte[] song = TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(3, 5));
        File.WriteAllBytes(Path.Combine(input, "a.gp"), song);
        File.WriteAllBytes(Path.Combine(input, "a copy.gp"), song);
    }

    [Fact]
    public async Task CancelWhileTheFolderIsRead_GivesACancelledResultWithoutSongs()
    {
        AddTwoEqualSongs();
        using var stop = new CancellationTokenSource();
        stop.Cancel();

        var result = await new BatchProcessor().RunAsync(Settings(CopyMode.RecycleBin), false, null, stop.Token);

        Assert.True(result.WasCancelled);
        Assert.Empty(result.Files);
        Assert.Equal(["Stopped by you while the songs folder was being read. Nothing was written."], result.Notices);
    }

    [Fact]
    public async Task CancelWhileCopiesAreLookedFor_AsksNothingMovesNothingAndStopsAllSongs()
    {
        AddTwoEqualSongs();
        using var stop = new CancellationTokenSource();
        var questions = new List<string>();
        var moved = new List<string>();
        var processor = new BatchProcessor(moveToRecycleBin: path =>
        {
            moved.Add(path);
            return "";
        });
        using var question = new RecycleBinQuestion(text =>
        {
            questions.Add(text);
            return true;
        }).Use();

        var result = await processor.RunAsync(Settings(CopyMode.RecycleBin), false, new OnTimeText("Looking for exact copies…", stop.Cancel), stop.Token);

        Assert.Empty(questions);
        Assert.Empty(moved);
        Assert.Equal([FileStatus.Cancelled, FileStatus.Cancelled], result.Files.Select(file => file.Status));
        Assert.Contains("Stopped by you: 2 songs were not started. Finished files are kept.", result.Notices);
        Assert.NotEqual("", result.ReportFolder);
    }

    [Fact]
    public async Task TwoEmptyFiles_AreNoCopiesAndBothSayTheyAreEmpty()
    {
        File.WriteAllBytes(Path.Combine(input, "A song.gp"), []);
        File.WriteAllBytes(Path.Combine(input, "Another song.gp"), []);

        var result = await new BatchProcessor().RunAsync(Settings(CopyMode.Skip), false, null, CancellationToken.None);

        Assert.Equal(2, result.Failed);
        Assert.All(result.Files, file => Assert.Contains("This file is empty", file.Reason, StringComparison.Ordinal));
        Assert.Empty(ExactCopies.Find([.. Directory.GetFiles(input)]));
    }

    [Fact]
    public void TheWindow_DoesNotSayNoSongsFoundForAStoppedLook()
    {
        string run = AppSource.File("ViewModels", "MainViewModel.Run.cs");

        Assert.Contains("FoundNoSongs = result.Files.Count == 0 && !result.WasCancelled;", run, StringComparison.Ordinal);
        Assert.Contains("FilesText = FoundNoSongs ? NoSongsFoundText", run, StringComparison.Ordinal);
    }
}
