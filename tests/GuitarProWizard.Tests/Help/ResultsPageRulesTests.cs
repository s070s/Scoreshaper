using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.Help;

/// <summary>The parts of the results page that only the App holds: read as text, as the other window rules are.</summary>
public sealed class ResultsPageRulesTests
{
    private static string AppFile(params string[] parts) =>
        File.ReadAllText(RepositoryFile.Path(["src", "GuitarProWizard.App", .. parts])).ReplaceLineEndings("\n");

    [Fact]
    public void TheRowMenu_TakesItsChoiceFromTheCoreRule_AndCanDragAsksWhetherTheRowPlays()
    {
        string menu = AppFile("ViewModels", "MainViewModel.RowMenu.cs");

        Assert.Contains("ResultRowActions.CanOpenSongRow(", menu, StringComparison.Ordinal);
        Assert.Contains("ResultRowActions.SongRowOpensItsPart(", menu, StringComparison.Ordinal);
        Assert.Contains("PartPlayback.WhyNotPlayable(FileState, OutputPaths)", AppFile("ViewModels", "ResultRow.cs"), StringComparison.Ordinal);
        Assert.Contains("Header=\"{Binding OpenInEditorText}\"", AppFile("MainWindow.xaml"), StringComparison.Ordinal);
    }

    [Fact]
    public void UndoOfADelete_LocksThePageWhileTheFilesComeBack()
    {
        string run = AppFile("ViewModels", "MainViewModel.Run.cs");
        string putBack = run[run.IndexOf("Task<RestoreResult> PutBackAsync(", StringComparison.Ordinal)..];

        Assert.Contains("IsMovingResults = true;", putBack, StringComparison.Ordinal);
        Assert.Contains("IsRunning = true;", putBack, StringComparison.Ordinal);
        Assert.Contains("ResultWords.PuttingBack(", putBack, StringComparison.Ordinal);
    }

    [Fact]
    public void ButtonsOfOldResults_AreGreyedForAnotherSongsFolder_AndAPickedKeyIsNotSaved()
    {
        string run = AppFile("ViewModels", "MainViewModel.Run.cs");

        Assert.Contains("CanRun() && ResultsAreOfThisFolder && KeyChoiceRows.Any(IsPicked)", run, StringComparison.Ordinal);
        Assert.Contains("CanExecute = nameof(CanRunAgain)", run, StringComparison.Ordinal);
        Assert.Matches(@"if \(ResultsAreOfThisFolder\)\n\s*\{\n\s*Settings\.SetKeyChoice\(file, key\);", run);
        Assert.Contains("RefreshResultsFolderButtons();", AppFile("ViewModels", "MainViewModel.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void SaveAsMyTuning_AsksBeforeItReplaces_AndThePresetQuestionWarns()
    {
        string tuning = AppFile("TuningWindow.xaml.cs");
        int ask = tuning.IndexOf("Replace the tuning {name}?", StringComparison.Ordinal);

        Assert.True(ask > 0 && ask < tuning.IndexOf("state.SaveAs(", StringComparison.Ordinal));
        Assert.Contains("DeleteQuestions.SavedPreset(name)", AppFile("PresetNameWindow.xaml.cs"), StringComparison.Ordinal);
        Assert.Contains("This cannot be undone.", GuitarProWizard.Core.Editing.DeleteQuestions.SavedPreset("Mine"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("QUICK-START.txt")]
    [InlineData("QUICK-START-Demo.txt")]
    public void TheQuickStart_SaysToExtractTheWholeFolder(string file)
    {
        string text = File.ReadAllText(RepositoryFile.Path("release", file));

        Assert.Contains("Extract All", text, StringComparison.Ordinal);
        Assert.Contains("Sounds", text, StringComparison.Ordinal);
    }

    [Fact]
    public void NoTextSaysToInstallAgain()
    {
        var sources = Directory.EnumerateFiles(RepositoryFile.Path("src"), "*.cs", SearchOption.AllDirectories);

        Assert.DoesNotContain(sources, path => File.ReadAllText(path).Contains("install ScoreShaper again", StringComparison.Ordinal));
    }
}
