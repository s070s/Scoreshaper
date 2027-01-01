using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>When the songs list is read again, the pause before the next song is read, and the Follow button that keeps its place.</summary>
public sealed class SongsListAndOpeningTests : IDisposable
{
    private readonly TempFolder folder = new("songslist");

    public void Dispose() => folder.Dispose();

    [Fact]
    public void ComingBack_StartsNoSecondReading_AndLeavesAPauseBetweenTwo()
    {
        var rereading = new FilesRereading();
        var start = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        Assert.True(rereading.MayReadOnReturn(start));

        rereading.Began(start);
        Assert.False(rereading.MayReadOnReturn(start + FilesRereading.Pause));

        rereading.Ended();
        Assert.False(rereading.MayReadOnReturn(start + TimeSpan.FromSeconds(1)));
        Assert.True(rereading.MayReadOnReturn(start + FilesRereading.Pause));
    }

    [Fact]
    public void AWrittenFolder_CountsWhenItIsOneOfTheTwoOrBelow()
    {
        string songs = Path.Combine(folder.Path, "Songs");
        string saved = Path.Combine(folder.Path, "Saved");

        Assert.True(FilesRereading.LiesIn(songs, songs, saved));
        Assert.True(FilesRereading.LiesIn(Path.Combine(saved, "below"), songs, saved));
        Assert.False(FilesRereading.LiesIn(songs + " old", songs, saved));
        Assert.False(FilesRereading.LiesIn("", songs, saved));
        Assert.True(FilesRereading.LiesIn(songs, Path.GetPathRoot(songs)!, ""));
    }

    [Fact]
    public void ASongReadAfterAFileWasAdded_HasIt()
    {
        string songs = Path.Combine(folder.Path, "Songs");
        Directory.CreateDirectory(songs);
        File.WriteAllText(Path.Combine(songs, "one.gp"), "x");
        Assert.Single(EditorFiles.Scan(songs, "").YourSongs);

        File.WriteAllText(Path.Combine(songs, "two.gp"), "x");

        Assert.Equal(2, EditorFiles.Scan(songs, "").YourSongs.Count);
    }

    [Fact]
    public void TheApp_PausesTheOldSongAfterTheQuestionAndBeforeTheCover()
    {
        string open = AppSource.Method(AppSource.File("ViewModels", "EditorViewModel.cs"), "private void OpenPath(string path, Action? whenShown)");

        int question = open.IndexOf("ConfirmLeave()", StringComparison.Ordinal);
        int pause = open.IndexOf("PauseOutOfReach();", StringComparison.Ordinal);
        int cover = open.IndexOf("IsOpening = true;", StringComparison.Ordinal);
        Assert.True(question >= 0 && pause > question && cover > pause);
    }

    [Fact]
    public void Follow_IsGreyedAndNeverLeavesTheRow()
    {
        string view = AppSource.File("EditorView.xaml");
        int start = view.IndexOf("<Button Content=\"Follow\"", StringComparison.Ordinal);
        string follow = view[start..view.IndexOf("/>", start, StringComparison.Ordinal)];

        Assert.DoesNotContain("Visibility", follow, StringComparison.Ordinal);
        Assert.Contains("IsEnabled=\"{Binding ShowsFollowButton}\"", follow, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.ShowOnDisabled=\"True\"", follow, StringComparison.Ordinal);
    }

    [Fact]
    public void TheApp_ReadsTheListOnReturnAfterARunAndAfterWriting()
    {
        Assert.Contains("Editor.Files.ReadAgainOnReturn();", AppSource.File("ViewModels", "MainViewModel.FrontPage.cs"));
        Assert.Contains("Editor.Files.RefreshAsync()", AppSource.File("ViewModels", "MainViewModel.Run.cs"));
        Assert.Contains("Files.ReadAgainAfterWriting(value)", AppSource.File("ViewModels", "EditorViewModel.cs"));
    }

    [Fact]
    public void TheApp_ReadsTheListOnceAfterAPlainSave_AndAfterExportSelectionMidi()
    {
        string editor = AppSource.File("ViewModels", "EditorViewModel.cs");

        Assert.Contains("if (!isCopy && !Files.Lists(saved.Folder))", AppSource.Method(editor, "private bool Write("));
        Assert.Contains("path => Files.ReadAgainAfterWriting(Path.GetDirectoryName(path) ?? \"\")", editor);
    }

    [Theory]
    [InlineData("F4", false, false, true, true)]
    [InlineData("Space", false, false, true, true)]
    [InlineData("F1", false, false, false, true)]
    [InlineData("F1", true, false, false, true)]
    [InlineData("OemQuestion", true, false, false, true)]
    [InlineData("Oem2", true, false, false, true)]
    [InlineData("D1", true, false, false, true)]
    [InlineData("D2", true, false, false, true)]
    [InlineData("D3", true, false, false, true)]
    [InlineData("LeftAlt", false, false, true, false)]
    [InlineData("F10", false, false, false, false)]
    [InlineData("F", false, false, true, false)]
    [InlineData("Delete", false, false, false, false)]
    [InlineData("S", true, false, false, false)]
    [InlineData("O", true, false, false, false)]
    [InlineData("Z", true, false, false, false)]
    [InlineData("Space", false, false, false, false)]
    public void WhileASongIsRead_OnlyTheKeysOfTheWholeProgramPass(string keyName, bool ctrl, bool shift, bool alt, bool passes)
    {
        Assert.Equal(passes, EditorKeys.PassesWhileOpening(keyName, ctrl, shift, alt));
    }

    [Fact]
    public void TheApp_LetsThoseKeysThrough_AndF6GoesToTheSongSearch()
    {
        string view = AppSource.File("EditorView.xaml.cs");
        string taken = AppSource.Method(view, "private void TakeKeyWhileOpening(");

        Assert.Contains("TakeKeyWhileOpening(eventArgs);", view);
        Assert.Contains("SongSearchBox.Focus();", taken);
        Assert.Contains("eventArgs.Handled = !EditorKeys.PassesWhileOpening(", taken);
    }

    [Fact]
    public void TheApp_TakesTheRedLineOfGoToAway_WhenTheNumberIsTypedAgain()
    {
        Assert.Contains("partial void OnGoToTextChanged(string value) => GoToMessage = \"\";", AppSource.File("ViewModels", "EditorViewModel.cs"));
    }

    [Theory]
    [InlineData("docs", "manual", "guide.md")]
    [InlineData("release", "QUICK-START.txt", "")]
    [InlineData("release", "QUICK-START-Demo.txt", "")]
    [InlineData("release", "itch-install.txt", "")]
    public void TheShownTexts_NameTheStartPage(string folderName, string second, string third)
    {
        string text = File.ReadAllText(GuitarProWizard.Tests.Playback.RepositoryFile.Path(folderName, second, third));

        Assert.DoesNotContain("front page", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheStoreTextAndTheSoundMessage_NameTheRealPages()
    {
        string store = File.ReadAllText(GuitarProWizard.Tests.Playback.RepositoryFile.Path("release", "STORE-LISTING.md"));

        Assert.DoesNotContain("steps of the front page", store);
        Assert.DoesNotContain("steps on the front page", store);
        Assert.Contains("in All settings, Sound.", AppSource.File("Sound", "SampledSynth.cs"));
    }
}
