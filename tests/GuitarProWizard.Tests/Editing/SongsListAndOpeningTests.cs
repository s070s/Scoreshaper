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
}
