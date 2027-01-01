using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Watching;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Help;

/// <summary>The results page, its tips and the watch folder: the rules in Core, and that the window uses them.</summary>
public sealed class WindowStateFixTests
{
    private static string Window(string name) => AppSource.File(name);

    private static string ViewModel(string name) => AppSource.File("ViewModels", name);

    [Fact]
    public void DeleteResults_StoppedBeforeAnythingMoved_IsSaidAndNothingElseIs()
    {
        var stoppedAtOnce = new CleanResult { WasStopped = true };
        var partly = new CleanResult { WasStopped = true, Removed = 3 };
        var moved = new CleanResult { Removed = 3 };
        var nothingMoved = new CleanResult();
        nothingMoved.NotMoved.Add(("a.mid", "open in another program"));

        Assert.Equal("You stopped it before anything was moved. All files are still in the save folder.", stoppedAtOnce.StoppedAtOnceText);
        Assert.Equal("", partly.StoppedAtOnceText);
        Assert.Equal("", moved.StoppedAtOnceText);
        Assert.Equal("", nothingMoved.StoppedAtOnceText);
        Assert.Contains("result.StoppedAtOnceText", AppSource.Method(ViewModel("MainViewModel.Run.cs"), "private void ShowCleanResult("));
    }

    [Fact]
    public void DeleteResults_DoesNotTellTheOldRunAgain()
    {
        Assert.Contains("if (!viewModel.IsMovingResults)\n            {\n                AnnounceRunEnd();", Window("MainWindow.xaml.cs").ReplaceLineEndings("\n"));
    }

    [Fact]
    public void TheEditorTip_ShowsOnTheStartPageOnly()
    {
        string page = ViewModel("MainViewModel.FrontPage.cs");

        Assert.Contains("public bool ShowEditorTip => ShowStartArea && ", page);
        Assert.Contains("[NotifyPropertyChangedFor(nameof(ShowEditorTip))]\n    private AppArea selectedArea", page);
    }

    [Fact]
    public void AChangedSettingThatIsPutBack_GivesTheSameResultsKey()
    {
        var settings = new WizardSettings();
        string before = PersonalSettings.ResultsKey(settings);

        settings.Split.BarsPerPart = 8;
        Assert.NotEqual(before, PersonalSettings.ResultsKey(settings));

        settings.Split.BarsPerPart = new SplitSettings().BarsPerPart;
        Assert.Equal(before, PersonalSettings.ResultsKey(settings));
    }

    [Fact]
    public void WhatARunDoesNotRead_IsNotInTheResultsKey()
    {
        var settings = new WizardSettings();
        string before = PersonalSettings.ResultsKey(settings);

        // The saved settings behind the window's names of PersonalSettings.DoesNotChangeRunOutput.
        settings.Output.BackupMinutes += 1;
        settings.Output.DragGapBars += 1;
        settings.Run.ParallelFiles = !settings.Run.ParallelFiles;
        settings.Editor.VelocityStep += 1;
        // And what is no setting of a run at all.
        settings.Run.ShowAllSettings = !settings.Run.ShowAllSettings;
        settings.PresetName = "Mine";
        settings.CheckedAddonVersion = "1";
        settings.MarkTipSeen("drag-parts");
        settings.Input.KeyChoices.Add(new KeyChoice { File = "a.gp", Key = "C", Stamp = "1" });

        Assert.Equal(before, PersonalSettings.ResultsKey(settings));
        Assert.Single(settings.Input.KeyChoices);
        Assert.All(["BackupMinutes", "DragGapBars", "ParallelFiles", "VelocityStep"], (string name) => Assert.True(PersonalSettings.DoesNotChangeRunOutput(name)));
    }

    [Fact]
    public void TheWindow_ComparesTheSettingsWithThoseOfTheResults()
    {
        string run = ViewModel("MainViewModel.Run.cs");

        Assert.Contains("PersonalSettings.ResultsKey(Settings.ToSettings()) != resultsKey", AppSource.Method(run, "private void MarkResultsStale("));
        Assert.Contains("ResultsAreStale = resultsKey != screenKey;", run);
    }

    [Fact]
    public void SpokenLines_PutAStopAfterEachLine()
    {
        Assert.Equal("", SpokenLines.Join([]));
        Assert.Equal("One note.", SpokenLines.Join(["One note."]));
        Assert.Equal("A part was cut. Notes: check it. Third.", SpokenLines.Join(["A part was cut", "Notes: check it.", "", "Third"]));
        Assert.Equal("This song could not be read.", SpokenLines.Join(["This song could not be read"]));
    }

    [Fact]
    public void ARow_TellsWhatToCheck_AndSoDoesTheStrip()
    {
        Assert.Contains("Property=\"AutomationProperties.HelpText\" Value=\"{Binding SpokenHelp, Mode=OneWay}\"", Window("MainWindow.xaml"));
        Assert.Contains("AutomationProperties.HelpText=\"{Binding SelectedDetailsHelp, Mode=OneWay}\"", Window("MainWindow.xaml"));
        Assert.Contains("SpokenLines.Join(Notes.Split(", ViewModel("ResultRow.cs"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(100)]
    public void TheRunningCount_EqualsTheCountOfTheWholeTable(int songsPerFill)
    {
        var all = new List<ResultLine>();
        var running = new ResultChipCounts(0, 0, 0);
        for (int fill = 0; fill < 3; fill++)
        {
            List<ResultLine> added = Enumerable.Range(0, songsPerFill).SelectMany(song => new[]
            {
                new ResultLine($"{fill}-{song}", "", true, song % 3 == 0, song % 4 == 1),
                new ResultLine($"{fill}-{song}", "Part 1", false, true, true),
            }).ToList();
            all.AddRange(added);
            running = ResultFilter.CountAfter(running, [], added.Where(line => line.IsSongRow));
        }

        Assert.Equal(ResultFilter.Count(all), running);
    }

    [Fact]
    public void TheTable_IsBuiltOffTheWindowsThread_AndTheSearchWaitsForAPause()
    {
        string run = ViewModel("MainViewModel.Run.cs");

        Assert.Contains("await Task.Run(() => RowsOf(tableFiles, isWatchBatch))", run);
        Assert.Contains("ResultFilter.CountAfter(ChipCounts, [], SongLinesOf(waitingRows))", AppSource.Method(run, "private void ShowFinishedSongs("));
        Assert.Contains("await Task.Delay(ResultSearchPause);", AppSource.Method(run, "private async Task FilterAfterPauseAsync("));
    }

    [Fact]
    public void ThePracticeControls_BelongToTheChosenRow_ElseToThePlayingOne()
    {
        string chosen = "chosen";
        string playing = "playing";

        Assert.Equal(chosen, PracticeRow.Of(chosen, playing, null, false));
        Assert.Equal(playing, PracticeRow.Of(null, playing, chosen, false));
        Assert.Null(PracticeRow.Of<string>(null, null, null, false));
        Assert.Equal(playing, PracticeRow.Of(null, null, playing, true));
        Assert.Null(PracticeRow.Of(null, null, playing, false));
        Assert.Contains("isRestartingPart = true;", ViewModel("MainViewModel.Practice.cs"));
        Assert.Contains("FollowControlsRow();", AppSource.Method(ViewModel("MainViewModel.Play.cs"), "partial void OnPlayingRowChanged("));
    }

    [Fact]
    public void TheDragTip_ScrollsOnlyWhenItAppears_AndGoesAwayWithTheTable()
    {
        string code = Window("MainWindow.xaml.cs");
        string window = Window("MainWindow.xaml");

        Assert.DoesNotContain("ScrollIntoView", AppSource.Method(code, "private void PlaceDragTip("));
        Assert.Contains("ScrollIntoView", AppSource.Method(code, "private void ShowDragTipRow("));
        Assert.Contains("ScrollViewer.ScrollChangedEvent", code);
        int grid = window.IndexOf("<!-- The table, its two lines and the tip are out of the way together", StringComparison.Ordinal);
        int tip = window.IndexOf("x:Name=\"DragTipPlace\"", StringComparison.Ordinal);
        int keys = window.IndexOf("<!-- The key choices:", StringComparison.Ordinal);
        Assert.True(grid >= 0 && grid < tip && tip < keys);
    }

    [Fact]
    public void Stop_WhileWatching_StartsNoSecondGroup() => AssertGroups(stopInTheFirstGroup: true, expected: 1);

    [Fact]
    public void WithoutStop_TheSongsThatArrivedMeanwhileRunNext() => AssertGroups(stopInTheFirstGroup: false, expected: 2);

    private static void AssertGroups(bool stopInTheFirstGroup, int expected)
    {
        var waiting = new WaitingSongs();
        waiting.Add(["a.gp"]);
        bool isWatching = true;
        var groups = new List<string>();

        Task<long?> loop = waiting.RunGroupsAsync(() => isWatching, () => null, group =>
        {
            groups.AddRange(group);
            if (groups.Count == 1)
            {
                waiting.Add(["b.gp"]);
                isWatching = !stopInTheFirstGroup;
            }

            return Task.CompletedTask;
        });

        Assert.True(loop.IsCompletedSuccessfully);
        Assert.Equal(expected, groups.Count);
    }

    [Fact]
    public void StopRun_EndsTheWatchingToo()
    {
        string run = ViewModel("MainViewModel.Run.cs");

        Assert.Contains("StopWatching();", AppSource.Method(run, "private void Cancel("));
        Assert.Contains("RunInfoTexts.StopRunHint(ResultsAreCatalogOnly, IsWatching)", run);
        Assert.Contains("and stop watching", GuitarProWizard.Core.Batch.RunInfoTexts.StopRunHint(false, true), StringComparison.Ordinal);
    }

    [Fact]
    public void TheTimeLine_OfARunOfSomeSongsCountsThem()
    {
        TimeSpan two = TimeSpan.FromSeconds(2);

        Assert.Equal($"Total time {TimeEstimator.FormatDuration(two)}", RunInfoTexts.TimeLine(null, two));
        Assert.Equal($"Last run: 1 song in {TimeEstimator.FormatDuration(two)}", RunInfoTexts.TimeLine(1, two));
        Assert.Equal($"Last run: 3 songs in {TimeEstimator.FormatDuration(two)}", RunInfoTexts.TimeLine(3, two));
        Assert.Equal($" (last run: 3 songs in {TimeEstimator.FormatDuration(two)}).", RunInfoTexts.SummaryTime(3, two));
    }

    [Fact]
    public void TheShortcutsSearch_FindsAKeyWithADotACommaOrAMinus()
    {
        IReadOnlyList<ShortcutRow> rows = AppKeys.Rows();

        Assert.All(AppKeys.Filter(rows, "Ctrl+."), row => Assert.Equal("Ctrl+.", row.Caption));
        Assert.NotEmpty(AppKeys.Filter(rows, "Ctrl+."));
        Assert.All(AppKeys.Filter(rows, "ctrl+,"), row => Assert.Equal("Ctrl+,", row.Caption));
        Assert.NotEmpty(AppKeys.Filter(rows, "ctrl+,"));
        Assert.Equal(AppKeys.Filter(rows, "Ctrl+Minus"), AppKeys.Filter(rows, "Ctrl+-"));
        Assert.NotEmpty(AppKeys.Filter(rows, "Ctrl+-"));
    }
}
