using System.Xml.Linq;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Small faults of the Editor's window, pinned in the App's source (the tests cannot run the App).</summary>
public class EditorWindowWiringTests
{
    private static XElement ViewElement(string name) =>
        AppSource.XamlFiles().Single(file => file.Name == "EditorView.xaml").Document.Descendants()
            .Single(element => element.Attributes().Any(attribute => attribute.Name.LocalName == "Name" && attribute.Value == name));

    private static string ViewModel(string file) => AppSource.File("ViewModels", file);

    [Fact]
    public void TheLineBetweenScoreAndRoll_NeverTakesTheKeyboard()
    {
        Assert.Equal("False", ViewElement("RollSplitter").Attribute("Focusable")?.Value);
    }

    [Fact]
    public void EnterInTheSavedNamesBox_DoesWhatSaveDoes()
    {
        Assert.Contains("EnterInNameBox.Runs(savedNames, () => SaveSaved(saved, savedNames.Text.Trim()));", AppSource.File("ToolDialog.Saved.cs"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("FretboardView")]
    [InlineData("PianoView")]
    public void TheSentenceOfABoard_StandsAboveIt(string board)
    {
        Assert.Equal("Top", ViewElement(board).Attribute("ToolTipService.Placement")?.Value);
    }

    [Fact]
    public void TheSentenceOfTheBendGraph_StandsAboveIt()
    {
        Assert.Contains("ToolTipService.SetPlacement(this, System.Windows.Controls.Primitives.PlacementMode.Top)", AppSource.File("BendGraphControl.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void ASaveThatIsNoCopy_RemembersTheViewAndTellsTheCheckList()
    {
        string write = AppSource.Method(ViewModel("EditorViewModel.cs"), "private bool Write(string path");
        int start = write.IndexOf("if (!isCopy)", StringComparison.Ordinal);
        string notACopy = write[start..write.IndexOf("\n        }\n", start, StringComparison.Ordinal)];

        int remembered = notACopy.IndexOf("RememberViewOfOpenSong();", StringComparison.Ordinal);
        Assert.True(remembered > notACopy.IndexOf("openSong = SongSaver.MovedTo(", StringComparison.Ordinal));
        Assert.True(remembered < notACopy.IndexOf("saveSettings();", StringComparison.Ordinal));
        Assert.Contains("screen.Review?.Saved();", notACopy, StringComparison.Ordinal);
        Assert.Equal(2, write.Split("RememberViewOfOpenSong();").Length);
        Assert.Equal(2, write.Split("Review?.Saved();").Length);
    }

    [Fact]
    public void ASongWithARememberedView_IsRememberedAgainWhenItOpens()
    {
        string apply = AppSource.Method(ViewModel("EditorViewModel.PianoRoll.cs"), "private void ApplyRememberedView(");

        Assert.DoesNotContain("return;", apply, StringComparison.Ordinal);
        Assert.Contains("RememberViewOfOpenSong();", apply, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCheckBar_FollowsTheList_AndTheMenuStillKnowsIt()
    {
        Assert.Contains("HasReview => screen?.Review is { IsBarShown: true };", ViewModel("EditorViewModel.Review.cs"), StringComparison.Ordinal);
        Assert.Contains("screen?.Review is not null,", ViewModel("EditorViewModel.Actions.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void AnOpenedSong_IsLookedAtAgainByTheFilesPanel()
    {
        Assert.Contains("Files.ShowOpened(result.Song.FilePath);", ViewModel("EditorViewModel.cs"), StringComparison.Ordinal);
        string opened = AppSource.Method(ViewModel("EditorFilesViewModel.cs"), "public void ShowOpened(");
        Assert.Contains("known.Forget(path);", opened, StringComparison.Ordinal);
        Assert.Contains("_ = RefreshAsync();", opened, StringComparison.Ordinal);
    }

    [Fact]
    public void WhileTheSongIsBuilt_CheckTheNotesAndLaterAreGrey()
    {
        string result = ViewModel("AudioViewModel.Result.cs");

        Assert.Contains("[NotifyCanExecuteChangedFor(nameof(CheckNotesCommand))]\n    [NotifyCanExecuteChangedFor(nameof(LaterCommand))]\n    private bool tempoBusy;", result, StringComparison.Ordinal);
        Assert.Contains("[RelayCommand(CanExecute = nameof(TempoIdle))]\n    private void CheckNotes()", result, StringComparison.Ordinal);
        Assert.Contains("[RelayCommand(CanExecute = nameof(TempoIdle))]\n    private void Later()", result, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("EditorView.xaml.cs", "private void OnSongDrop(", "Model?.OpenDropped(")]
    [InlineData("AudioView.xaml.cs", "private void OnSoundDrop(", "model.Audio.DropFile(")]
    [InlineData("PianoRollView.xaml.cs", "private void OnSurfaceDrop(", "model.AddDroppedMidi(")]
    [InlineData("MainWindow.xaml.cs", "private void OnSongsFolderDrop(", "viewModel.UseDroppedFolder(")]
    public void ADrop_DoesItsWorkAfterTheDropCall(string file, string method, string work)
    {
        string drop = AppSource.Method(AppSource.File(file), method);

        int after = drop.IndexOf("AfterDrop.Run(", StringComparison.Ordinal);
        Assert.True(after >= 0);
        Assert.True(drop.IndexOf(work, StringComparison.Ordinal) > after);
        Assert.Contains("window?.Activate();", AppSource.File("AfterDrop.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void AZoomStepThatChangesNothing_SavesNothing()
    {
        string zoom = AppSource.Method(ViewModel("EditorViewModel.cs"), "public void ChangeZoom(");

        Assert.True(zoom.IndexOf("return;\n        }\n\n        RememberView();", StringComparison.Ordinal) > 0);
    }

    [Fact]
    public void QuickSaves_WaitInOnePlace_AndClosingStillSavesEverything()
    {
        Assert.Contains("SaveTimer.For(() => SaveLastSettings(flushToDisk: false))).Ask();", ViewModel("MainViewModel.cs"), StringComparison.Ordinal);
        Assert.DoesNotContain("saveTimer", ViewModel("PianoRollViewModel.cs"), StringComparison.Ordinal);
        Assert.Contains("viewModel.SaveLastSettings();", AppSource.Method(AppSource.File("MainWindow.xaml.cs"), "private void OnClosing("), StringComparison.Ordinal);
    }
}
