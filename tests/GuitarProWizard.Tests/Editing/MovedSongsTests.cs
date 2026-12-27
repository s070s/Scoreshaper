using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Editing;

/// <summary>What is kept for a song follows it when the songs folder moves.</summary>
public sealed class MovedSongsTests : IDisposable
{
    private const string TwoTracks = "\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 0.6 | \\track \"B\" :4 7.6 7.6 7.6 7.6 | ";
    private const string SongName = "band.gp";

    private readonly TempFolder temp = new("moved");

    public void Dispose() => temp.Dispose();

    private string Folder(string name)
    {
        string folder = Path.Combine(temp.Path, name);
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static string SongIn(string folder)
    {
        string song = Path.Combine(folder, SongName);
        File.WriteAllText(song, "music");
        return song;
    }

    private MovedSongs Lists() => new(Parts(), new TrackColourStore(Folder("lists")), new TrackRangeStore(Folder("lists")), Audio());

    private PartStore Parts() => new(Folder("lists"));

    private BackingAudioStore Audio() => new(Folder("lists"));

    private void SavePart(string song, params string[] names)
    {
        Score score = TestSongs.FromAlphaTex(TwoTracks);
        foreach (string name in names)
        {
            Assert.Equal("", SongParts.Add(score, name, out var part));
            part!.Tracks.Add(score.Tracks[0]);
        }

        Parts().Save(song, score);
    }

    private List<string> PartsOf(string song)
    {
        Score score = TestSongs.FromAlphaTex(TwoTracks);
        Parts().Load(song, score);
        return SongParts.Of(score).Select(part => part.Name).ToList();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Follow_CopiesWhatIsKeptToTheSongInTheNewFolder(bool isOldFileStillThere)
    {
        string oldFolder = Folder("old");
        string oldSong = SongIn(oldFolder);
        string newSong = SongIn(Folder("new"));
        SavePart(oldSong, "Bass");
        Audio().Save(oldSong, Path.Combine(oldFolder, SongName), 1.5);
        if (!isOldFileStillThere)
        {
            File.Delete(oldSong);
        }

        Lists().Follow(FolderMove.Between(oldFolder, Folder("new")));

        Assert.Contains("Bass", PartsOf(newSong));
        // A file that was moved leaves no second old place behind; one that is still there keeps its own.
        Assert.Equal(isOldFileStillThere, PartsOf(oldSong).Contains("Bass"));
        Assert.Equal(new BackingAudioEntry(newSong, 1.5), Audio().Load(newSong));
    }

    [Fact]
    public void Follow_KeepsTheOldEntryOfAMovedFile_WhenTheNewPathHasItsOwn()
    {
        string oldFolder = Folder("old");
        string oldSong = SongIn(oldFolder);
        string newSong = SongIn(Folder("new"));
        SavePart(oldSong, "Old");
        SavePart(newSong, "New");
        File.Delete(oldSong);

        Lists().Follow(FolderMove.Between(oldFolder, Folder("new")));

        Assert.Contains("Old", PartsOf(oldSong));
        Assert.Contains("New", PartsOf(newSong));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ListEntries_TheOldViewGoesOnlyWithTheOldFile(bool isOldFileStillThere)
    {
        string oldFolder = Folder("old");
        string oldSong = SongIn(oldFolder);
        string newSong = SongIn(Folder("new"));
        var editor = new EditorSettings();
        editor.SongViews.Add(new SongViewEntry { Path = oldSong, View = MusicViewKind.Roll });
        if (!isOldFileStillThere)
        {
            File.Delete(oldSong);
        }

        MovedListEntries.Find(FolderMove.Between(oldFolder, Folder("new")), [], [oldSong]).ApplyTo(editor);

        Assert.Equal(MusicViewKind.Roll, RollSongViews.ViewOf(editor, newSong));
        Assert.Equal(isOldFileStillThere, RollSongViews.ViewOf(editor, oldSong) is not null);
    }

    [Fact]
    public void Follow_LeavesAnEntryTheNewPathHas_AndASongThatIsNotInTheNewFolder()
    {
        string oldFolder = Folder("old");
        string oldSong = SongIn(oldFolder);
        string newSong = SongIn(Folder("new"));
        string stayed = Path.Combine(oldFolder, "stayed.gp");
        File.WriteAllText(stayed, "music");
        SavePart(oldSong, "Old");
        SavePart(newSong, "New");
        SavePart(stayed, "Old");

        Lists().Follow(FolderMove.Between(oldFolder, Folder("new")));

        Assert.Contains("New", PartsOf(newSong));
        Assert.DoesNotContain("Old", PartsOf(newSong));
        Assert.DoesNotContain("Old", PartsOf(Path.Combine(Folder("new"), "stayed.gp")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Follow_BackToAFolderThatHasAnOlderEntry_ExchangesThemOnlyWhenTheLastDriveIsGone(bool isLastDriveMissing)
    {
        string first = Folder("e");
        string second = Folder("f");
        string firstSong = SongIn(first);
        string secondSong = SongIn(second);
        SavePart(firstSong, "A");
        SavePart(secondSong, "A", "B");

        Lists().Follow(FolderMove.Between(second, first, _ => !isLastDriveMissing));

        Assert.Equal(isLastDriveMissing, PartsOf(firstSong).Contains("B"));
        Assert.Equal(!isLastDriveMissing, PartsOf(secondSong).Contains("B"));
    }

    [Fact]
    public void Follow_AnOldFolderThatWasNeverOnThisPc_CopiesByTheRelativePaths()
    {
        const string NeverHere = @"Q:\Songs";
        SavePart(Path.Combine(NeverHere, SongName), "Bass");
        string newSong = SongIn(Folder("new"));

        Lists().Follow(FolderMove.Between(NeverHere, Folder("new"), _ => false));

        Assert.Contains("Bass", PartsOf(newSong));
    }

    [Fact]
    public void ListEntries_APinChangesOnlyWhenTheOldFileIsGone_AndAViewIsCopied()
    {
        string oldFolder = Folder("old");
        string kept = SongIn(oldFolder);
        string gone = Path.Combine(oldFolder, "gone.gp");
        string newKept = SongIn(Folder("new"));
        string newGone = Path.Combine(Folder("new"), "gone.gp");
        File.WriteAllText(newGone, "music");
        var editor = new EditorSettings { PinnedSongs = [kept, gone], RecentSongs = [gone] };
        editor.SongViews.Add(new SongViewEntry { Path = kept, View = MusicViewKind.Roll });

        var moved = MovedListEntries.Find(FolderMove.Between(oldFolder, Folder("new")), [kept, gone, gone], [kept]);
        moved.ApplyTo(editor);

        Assert.Equal([kept, newGone], editor.PinnedSongs);
        Assert.Equal([newGone], editor.RecentSongs);
        Assert.Equal(MusicViewKind.Roll, RollSongViews.ViewOf(editor, newKept));
        Assert.Equal(MusicViewKind.Roll, RollSongViews.ViewOf(editor, kept));
    }
}
