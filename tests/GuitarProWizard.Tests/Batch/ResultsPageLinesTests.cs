using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Watching;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Batch;

/// <summary>The lines, notices and tooltips of the results page: watch folder, greyed buttons, search count and stopped catalogue.</summary>
public sealed class ResultsPageLinesTests : IDisposable
{
    private readonly TempFolder temp = new("page-lines");
    private readonly string input;
    private readonly string output;

    public ResultsPageLinesTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
    }

    public void Dispose() => temp.Dispose();

    private WizardSettings SettingsFor(string preset)
    {
        var settings = BuiltInPresets.Create(preset);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        return settings;
    }

    private void AddSongs(int count)
    {
        for (int index = 0; index < count; index++)
        {
            var frets = new[] { index, 1, 2, 3, 4, 5, 6, 7 };
            File.WriteAllBytes(Path.Combine(input, $"g{index:00}.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(frets)));
        }
    }

    /// <summary>Reports at once on the calling thread, so the stop comes before the next song begins.</summary>
    private sealed class StopAfterFirstSong(CancellationTokenSource stop) : IProgress<BatchProgress>
    {
        public void Report(BatchProgress value)
        {
            if (value.FilesDone >= 1)
            {
                stop.Cancel();
            }
        }
    }

    private static string ViewModel(string name) => AppSource.File("ViewModels", name);

    // ----- The big line of the card and the empty table -----

    [Theory]
    [InlineData(true, true, "Making files: song 1 of 2", "Song 0 of 2", "Watching Songs")]
    [InlineData(false, true, "Making files: song 1 of 2", "Song 0 of 2", "Making files: song 1 of 2")]
    [InlineData(false, false, "Making files: song 2 of 2", "No run yet", "No run yet")]
    [InlineData(false, false, "", "60 parts from 12 songs", "60 parts from 12 songs")]
    public void CardTitle_OfEveryState(bool isWatching, bool isMakingRun, string runningTitle, string filesText, string expected) =>
        Assert.Equal(expected, RunInfoTexts.CardTitle(isWatching, "Songs", isMakingRun, runningTitle, filesText));

    [Theory]
    [InlineData(false, "No run yet")]
    [InlineData(true, "Song 1 of 1")]
    public void CardTextAfterWatching_WithNoSong_IsNoRunYet(bool wasSongProcessed, string expected) =>
        Assert.Equal(expected, RunInfoTexts.CardTextAfterWatching("Song 1 of 1", wasSongProcessed));

    [Theory]
    [InlineData(true, false, "", ResultChip.All, "Waiting for new songs…")]
    [InlineData(true, true, "zzz", ResultChip.All, "No song or part matches.")]
    [InlineData(true, true, "", ResultChip.Failed, "No failed songs.")]
    [InlineData(false, true, "zzz", ResultChip.Failed, "No song or part matches.")]
    [InlineData(false, true, "", ResultChip.Skipped, "No skipped songs.")]
    [InlineData(false, false, "", ResultChip.All, "the how-to")]
    public void EmptyTableText_NamesTheFilterBeforeWatching(bool isWatching, bool isHidingAll, string search, ResultChip chip, string expected) =>
        Assert.Equal(expected, RunInfoTexts.EmptyTableText(isWatching, isHidingAll, search, chip, "the how-to"));

    [Fact]
    public void EveryEmptyingOfThePage_GoesThroughOneMethod()
    {
        string run = ViewModel("MainViewModel.Run.cs");
        string watch = ViewModel("MainViewModel.Watch.cs");

        Assert.Contains("EmptyPage(", AppSource.Method(run, "private void ShowNoRunYet("));
        Assert.Contains("EmptyPage(", AppSource.Method(run, "private void PrepareForRun("));
        Assert.Contains("EmptyPage(", AppSource.Method(watch, "private void ShowEmptySession("));
        Assert.Contains("RunSizeNotice = \"\";", AppSource.Method(run, "private void EmptyPage("));
        Assert.Contains("ShowExpectedTime();", AppSource.Method(watch, "partial void OnIsWatchingChanged("));
        Assert.Contains("RunInfoTexts.CardTextAfterWatching(", AppSource.Method(watch, "private void StopWatching("));
    }

    [Fact]
    public void ANewTable_ShowsAllRows_AndAWatchBatchKeepsTheFilter()
    {
        string prepare = AppSource.Method(ViewModel("MainViewModel.Run.cs"), "private void PrepareForRun(");

        Assert.Contains("if (!isWatchBatch)\n        {\n            Results = [];\n            ShowAllRows();", prepare);
        Assert.Contains("ShowAllRows();", AppSource.Method(ViewModel("MainViewModel.Watch.cs"), "private void ShowEmptySession("));
    }

    // ----- Songs that are gone -----

    [Fact]
    public void FilesStillThere_LeavesOutARenamedSong()
    {
        File.WriteAllText(Path.Combine(input, "new name.gp"), "x");

        Assert.Equal(["new name.gp"], FolderPaths.FilesStillThere(input, ["old name.gp", "new name.gp"]));
    }

    [Fact]
    public async Task ARunOfSongsThatAreGone_DoesNotSayTheFolderHasNoSongs()
    {
        AddSongs(1);

        var result = await new BatchProcessor().RunAsync(SettingsFor("Every 8 bars"), false, null, CancellationToken.None, ["gone.gp"]);

        Assert.Empty(result.Files);
        Assert.DoesNotContain(result.Notices, notice => notice.StartsWith("No songs found", StringComparison.Ordinal));
    }

    [Fact]
    public void TheApp_RunsOnlySongsThatAreStillThere()
    {
        Assert.Contains("FolderPaths.FilesStillThere(", AppSource.Method(ViewModel("MainViewModel.Watch.cs"), "private async Task ProcessWaitingSongsAsync("));
        string move = AppSource.Method(ViewModel("MainViewModel.Run.cs"), "private async Task MoveChosenSongsAsync(");
        Assert.Contains("FolderPaths.FilesStillThere(", move);
        Assert.Contains("RunInfoTexts.GoneSongsNotice(", move);
    }

    [Fact]
    public void GoneSongsNotice_NamesOneSongAndCountsMany()
    {
        Assert.Equal(
            "1 song was not moved, because it is no longer in the songs folder: name.gp. Press Preview or Process to read the folder again.",
            RunInfoTexts.GoneSongsNotice([Path.Combine("sub", "name.gp")]));
        Assert.StartsWith(
            "7 songs were not moved, because they are no longer in the songs folder: a.gp, b.gp, c.gp, d.gp, e.gp and 2 more.",
            RunInfoTexts.GoneSongsNotice(["a.gp", "b.gp", "c.gp", "d.gp", "e.gp", "f.gp", "g.gp"]));
    }

    // ----- Greyed buttons -----

    [Theory]
    [InlineData(true, false, "", "Not ready yet: a run is going.")]
    [InlineData(true, true, "", "Not ready yet: a run is going.")]
    [InlineData(false, true, "", "Not ready yet: the watch folder is on. Press Stop first.")]
    [InlineData(false, false, "Choose a folder.", "Not ready yet: Choose a folder.")]
    [InlineData(false, false, "", null)]
    public void NotReadyReason_OfEveryState(bool isRunning, bool isWatching, string firstProblem, string? expected) =>
        Assert.Equal(expected, RunInfoTexts.NotReadyReason(isRunning, isWatching, firstProblem));

    [Theory]
    [InlineData("Mine", false, "Not while songs are processed or a folder is watched.")]
    [InlineData(null, true, "There is no preset to go back to. Choose one on Start, under What to do.")]
    [InlineData("Mine", true, "Put the settings of \"Mine\" back. The songs folder and the save folder stay.")]
    public void ResetToPresetHint_SaysWhyItIsGreyed(string? presetName, bool isIdle, string expected) =>
        Assert.Equal(expected, RunInfoTexts.ResetToPresetHint(presetName, isIdle));

    [Fact]
    public void TheButtons_AskTheSameReason_AndAreToldWhenWatchingChanges()
    {
        string run = ViewModel("MainViewModel.Run.cs");
        string watch = ViewModel("MainViewModel.Watch.cs");

        Assert.Contains("private bool CanRun() => NotReadyReason() is null;", run);
        Assert.Contains("nameof(RunAgainAndReplaceCommand), nameof(ResetToPresetCommand))]\n    private bool isRunning;", run);
        Assert.Contains("nameof(RunAgainAndReplaceCommand), nameof(ResetToPresetCommand))]\n    private bool isWatching;", watch);
        Assert.Contains("nameof(DeleteResultsHint), nameof(ResetToPresetHint))]", watch);
        Assert.Contains("Settings are locked while the watch folder is on.", AppSource.File("MainWindow.xaml"));
        Assert.Contains("Settings are locked while the watch folder is on.", AppSource.File("SettingsPage.xaml"));
    }

    // ----- The Demo count -----

    [Theory]
    [InlineData(true, false, "Demo: 0 of 10 songs saved", true)]
    [InlineData(true, true, "Demo: 6 of 10 songs saved", false)]
    [InlineData(false, false, "Demo: 6 of 10 songs saved", false)]
    [InlineData(true, false, "", false)]
    public void ShowsDemoRun_NotWhileFilesAreMoved(bool isRunning, bool isMovingResults, string text, bool expected)
    {
        Assert.Equal(expected, RunInfoTexts.ShowsDemoRun(isRunning, isMovingResults, text));
        Assert.Contains("RunInfoTexts.ShowsDemoRun(IsRunning, IsMovingResults, DemoRunText)", ViewModel("MainViewModel.Run.cs"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DemoLimitNotice_WhileWatching_SaysToPressStop(bool isWatched)
    {
        AddSongs(12);
        var session = isWatched ? new WatchSession() : null;

        var result = await new BatchProcessor(songLimit: 10).RunAsync(SettingsFor("Every 8 bars"), false, null, CancellationToken.None, watchSession: session);

        string notice = Assert.Single(result.Notices, text => text.StartsWith("Demo version", StringComparison.Ordinal));
        string expected = isWatched
            ? "To go on, press Stop, move the finished songs out of the songs folder, then press Process. The full version"
            : "To go on, move the finished songs out of the songs folder, then press Process again. The full version";
        Assert.Contains(expected, notice);
    }

    // ----- The search count -----

    [Theory]
    [InlineData(" ", 12, 12, "")]
    [InlineData("a", 3, 12, "3 of 12 songs")]
    [InlineData("a", 1, 12, "1 of 12 songs")]
    [InlineData("a", 1, 1, "1 of 1 song")]
    [InlineData("zzz", 0, 12, "No song or part matches.")]
    public void SearchCountLine_CountsTheSongsLeft(string search, int shown, int total, string expected) =>
        Assert.Equal(expected, RunInfoTexts.SearchCountLine(search, shown, total));

    [Fact]
    public void TheSearchCount_IsSpokenOnlyWhenItWasAskedFor()
    {
        string window = AppSource.File("MainWindow.xaml");

        Assert.Contains("app:LiveText.Announces=\"True\" app:LiveText.Watched=\"{Binding SpokenSearchCount}\"", window);
        Assert.Contains("<Run Text=\"{Binding SearchCountText, Mode=OneWay}\" />", window);
        Assert.DoesNotContain("SpokenSearchCount = ", AppSource.Method(ViewModel("MainViewModel.SearchCount.cs"), "private void ShowSearchCount("));
    }

    // ----- The catalogue of a stopped run -----

    [Fact]
    public async Task AStoppedCatalogueRun_SaysHowManySongsItHolds_AndNothingOfFiles()
    {
        AddSongs(6);
        var settings = SettingsFor("Every 8 bars");
        settings.Output.Format = OutputFormat.CatalogOnly;
        settings.Run.ParallelFiles = false;
        using var stop = new CancellationTokenSource();

        var result = await new BatchProcessor().RunAsync(settings, false, new StopAfterFirstSong(stop), stop.Token);

        string sentence = CatalogWriter.StoppedSentence(result.Files);
        Assert.Matches("^The catalogue holds [1-5] of 6 songs, because you stopped the run\\.$", sentence);
        Assert.Contains(sentence, File.ReadAllText(Path.Combine(result.ReportFolder, CatalogWriter.HtmlFileName)));
        string stopped = Assert.Single(result.Notices, text => text.StartsWith("Stopped by you", StringComparison.Ordinal));
        Assert.DoesNotContain("Finished files are kept.", stopped);
    }

    [Fact]
    public async Task AFinishedCatalogueRun_HasNoSuchSentence()
    {
        AddSongs(2);
        var settings = SettingsFor("Every 8 bars");
        settings.Output.Format = OutputFormat.CatalogOnly;

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        Assert.Equal("", CatalogWriter.StoppedSentence(result.Files));
        Assert.DoesNotContain("because you stopped", File.ReadAllText(Path.Combine(result.ReportFolder, CatalogWriter.HtmlFileName)));
        Assert.Contains("CatalogWriter.StoppedSentence(result.Files)", ViewModel("MainViewModel.Run.cs"));
    }

    // ----- The example under the File name box -----

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task FileNameExample_IsTheNameTheRunGives(bool folderPerTrack, bool folderPerInstrument)
    {
        File.WriteAllBytes(Path.Combine(input, "Song.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 1, 2, 3)));
        var settings = SettingsFor("Every 8 bars");
        settings.Tracks.OutputFiles = OutputFilesMode.OnePerFamily;
        settings.Output.FileNameTemplate = "{song}";
        settings.Output.FolderPerTrack = folderPerTrack;
        settings.Output.FolderPerInstrument = folderPerInstrument;

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        string written = result.Files.Single().Parts.SelectMany(part => part.Outputs).First();
        Assert.Equal(Path.GetFileNameWithoutExtension(written), SettingRules.FileNameExample(settings, "Song"));
        Assert.Contains("SettingRules.FileNameExample(settings, FirstSongName())", ViewModel("SettingsViewModel.More.cs"));
        Assert.Contains("OnPropertyChanged(nameof(FileNameExample));", AppSource.Method(ViewModel("SettingsViewModel.More.cs"), "public bool FolderPerInstrument"));
    }

    // ----- Three small ones -----

    [Fact]
    public void TheHearAnswer_GoesWithTheChoiceItSpokeAbout()
    {
        string pane = ViewModel("FretboardPaneViewModel.cs");

        Assert.Contains("HearProblem = \"\";", AppSource.Method(pane, "partial void OnScaleNameChanged("));
        Assert.Contains("HearProblem = \"\";", AppSource.Method(pane, "partial void OnScaleRootChanged("));
        Assert.Contains("if (staff != shownStaff)\n        {\n            HearProblem = \"\";", AppSource.Method(pane, "public void Refresh("));
    }

    [Fact]
    public void TheLookSentence_AlsoFollowsWindows() =>
        Assert.Contains("AppLook.ScoreColoursChanged += () => OnPropertyChanged(nameof(ResultLook));", ViewModel("SettingsTexts.cs"));
}
