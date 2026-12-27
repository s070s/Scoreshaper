using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Help;

/// <summary>Small faults of the Start page and the settings: their words, their menus and when the memory is cleaned up.</summary>
public class StartPageWordsTests
{
    private const string EmptyPartSentence = "There is an empty part between commas. Remove the extra comma.";

    private static string Document(params string[] names) => AppSource.File(["..", "..", .. names]);

    private static string ViewModel(string name) => AppSource.File("ViewModels", name);

    [Fact]
    public void MissingSaveFolder_TheTooltipAlsoSaysItMayHaveBeenMoved() =>
        Assert.Contains("The save folder is not there. Process makes it; if you renamed or moved it, press Change… in step 3 and choose it.",
            ViewModel("MainViewModel.cs"));

    [Fact]
    public void ShowFailedSongs_ClosesTheKeyChoices() =>
        Assert.Contains("IsKeysViewOpen = false;", AppSource.Method(ViewModel("MainViewModel.Run.cs"), "private void ShowFailedSongs("));

    [Fact]
    public void TheSearch_IsGivenThePartsNumberAndItsFiles()
    {
        string row = ViewModel("ResultRow.cs");

        Assert.Contains("IsSkipped, IsSongSkipped, PartNumber)", row);
        Assert.Contains("{number} {PartText} {Section} {FileNames}", AppSource.Method(row, "private string SearchText("));
    }

    [Fact]
    public void DeleteResults_CountsOffTheWindowsThread() =>
        Assert.Contains("Task.Run(() => OutputCleaner.Plan(", AppSource.Method(ViewModel("MainViewModel.Run.cs"), "private async Task<CleanPlan?> CountResultsAsync("));

    [Fact]
    public void MemoryCleanUp_ABigRunThatEndsWhileASongPlays_IsDoneOnceAfterTheStop()
    {
        var cleanUp = new MemoryCleanUp();

        cleanUp.AfterRun(300, isWatchBatch: false);

        Assert.False(cleanUp.TakeDue(isSoundPlaying: true));
        Assert.True(cleanUp.TakeDue(isSoundPlaying: false));
        Assert.False(cleanUp.TakeDue(isSoundPlaying: false));
    }

    [Fact]
    public void MemoryCleanUp_ASmallRun_AsksForNone()
    {
        var cleanUp = new MemoryCleanUp();

        cleanUp.AfterRun(199, isWatchBatch: false);

        Assert.False(cleanUp.TakeDue(isSoundPlaying: false));
    }

    [Fact]
    public void MemoryCleanUp_WatchedSongs_CountOnceWhenWatchingStops()
    {
        var cleanUp = new MemoryCleanUp();
        cleanUp.AfterRun(150, isWatchBatch: true);
        cleanUp.AfterRun(150, isWatchBatch: true);
        Assert.False(cleanUp.TakeDue(isSoundPlaying: false));

        cleanUp.AfterWatching();

        Assert.True(cleanUp.TakeDue(isSoundPlaying: false));
        cleanUp.AfterWatching();
        Assert.False(cleanUp.TakeDue(isSoundPlaying: false));
    }

    [Fact]
    public void TheApp_CleansUpMemoryOnlyByTheRule()
    {
        string run = ViewModel("MainViewModel.Run.cs");

        Assert.Contains("memoryCleanUp.AfterRun(", AppSource.Method(run, "private async Task RunBatchAsync("));
        Assert.Contains("Editor.IsSongPlaying", AppSource.Method(run, "private void CleanUpMemoryWhenQuiet("));
        Assert.Contains("memoryCleanUp.AfterWatching();", AppSource.Method(ViewModel("MainViewModel.Watch.cs"), "private void StopWatching("));
    }

    [Theory]
    [InlineData("Vocals, Guitars,")]
    [InlineData("Vocals,, Bass")]
    public void FamilyOrder_AnExtraComma_IsNamed(string familyOrder) =>
        Assert.Equal(EmptyPartSentence, new ReorderOperation().Validate(new TrackOperationSettings { FamilyOrder = familyOrder }));

    [Fact]
    public void NoteRanges_AnExtraComma_IsNamed()
    {
        Assert.False(PitchRanges.TryParse("E1-B2, C3-B4,", out _, out string error));
        Assert.Equal(EmptyPartSentence, error);
    }

    [Fact]
    public void Tracks_NoTickLeft_SaysWhyTheTickComesBack()
    {
        Assert.Equal("At least one track must stay. Tick another track first.", TrackTickNotice.For([false, false]));
        Assert.Equal("", TrackTickNotice.For([false, true]));
        Assert.Contains("TrackTickNotice.For(ticked)", AppSource.Method(ViewModel("SongLookups.cs"), "private void OnTickChanged("));
    }

    [Fact]
    public void VerifyFiles_TheSettingsSayWhatIsCheckedForEachKind() =>
        Assert.Contains("Opens each new file again and checks it: bars, tracks and notes in Guitar Pro files, readable and complete in the others.",
            AppSource.File("SettingsPage.xaml"));

    [Fact]
    public void VerifyFiles_TheGuideSaysWhatIsCheckedForEachKind() =>
        Assert.Contains("checks it: bars, tracks and notes in Guitar Pro files, readable and complete in the others; a file that fails is deleted",
            Document("docs", "manual", "guide.md"));

    [Fact]
    public void TrimEmptyBars_SaysThatARepeatStaysWhole() =>
        Assert.Contains("A repeat that plays but starts or ends with silent bars stays whole while Keep repeats whole is on",
            AppSource.File("SettingsPage.xaml"));

    [Fact]
    public void TheFrontPage_HasOneThreeDotButton_ThatAlsoSavesThePreset()
    {
        string window = AppSource.File("MainWindow.xaml");

        Assert.DoesNotContain("Preset menu", window);
        int menu = window.IndexOf("AutomationProperties.Name=\"More actions\"", StringComparison.Ordinal);
        int menuEnd = window.IndexOf("</ContextMenu>", menu, StringComparison.Ordinal);
        Assert.Contains("Save as preset…", window[menu..menuEnd]);
    }

    [Theory]
    [InlineData("release", "QUICK-START.txt")]
    [InlineData("release", "QUICK-START-Demo.txt")]
    [InlineData("docs/manual", "guide.md")]
    public void TheDocuments_NameNoMoreButtonOnTheFrontPage(string folder, string name)
    {
        string text = Document(folder, name);

        Assert.DoesNotContain("under \"More\"", text);
        Assert.DoesNotContain("**Delete results…** (under **More**)", text);
        Assert.DoesNotContain("**More** next to Process", text);
        Assert.DoesNotContain("next to \"More\"", text);
    }

    [Fact]
    public void Notices_ScrollAndLeaveTheTableItsRows()
    {
        Assert.Contains("x:Name=\"NoticesScroll\"", AppSource.File("MainWindow.xaml"));
        string code = AppSource.File("MainWindow.xaml.cs");
        Assert.Contains("RunArea.ActualHeight - LeastResultsCardHeight()", code);
        Assert.Contains("ContentScroll.ScrollToVerticalOffset(", AppSource.Method(code, "private void OnNoticesMouseWheel("));
        Assert.Contains("NoticesPanel.Children.OfType<InfoBar>()", code);
    }
}
