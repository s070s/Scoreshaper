using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>What is kept for a song follows it when it is moved in Windows under the same name.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldPlaceTests : IDisposable
{
    private const string TwoTracks = "\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 0.6 | \\track \"B\" :4 7.6 7.6 7.6 7.6 | ";
    private const string UnclearKey = "\\title \"T\" . :4 3.5 0.4 2.4 0.3 | 2.3 3.5 0.4 2.4 |";
    private const string SongName = "band.gp";

    private readonly TempFolder temp = new("oldplace");
    private readonly string songs;
    private readonly string saves;
    private readonly string lists;

    public OldPlaceTests()
    {
        songs = Folder("songs");
        saves = Folder("saves");
        lists = Folder("lists");
    }

    public void Dispose() => temp.Dispose();

    private string Folder(string name)
    {
        string folder = Path.Combine(temp.Path, name);
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static string FileIn(string folder, string name = SongName)
    {
        string file = Path.Combine(folder, name);
        File.WriteAllText(file, "music");
        return file;
    }

    private PartStore Parts() => new(lists);

    private TrackColourStore Colours() => new(lists);

    private TrackRangeStore Ranges() => new(lists);

    private BackingAudioStore Audio() => new(lists);

    private void KeepFor(string song)
    {
        Score score = TestSongs.FromAlphaTex(TwoTracks);
        Assert.Equal("", SongParts.Add(score, "Bass", out var part));
        part!.Tracks.Add(score.Tracks[0]);
        TrackColours.Set(score.Tracks[0], 3);
        TrackRanges.Set(score.Tracks[0], new PitchRange(36, 88));
        Parts().Save(song, score);
        Colours().Save(song, score);
        Ranges().Save(song, score);
    }

    private Score Opened(string song)
    {
        Score score = TestSongs.FromAlphaTex(TwoTracks);
        Parts().Load(song, score);
        Colours().Load(song, score);
        Ranges().Load(song, score);
        return score;
    }

    private string? Find(string songPath, params string[] kept) => OldPlaceFinder.Find(songPath, kept, songs, saves);

    private string? FindFor(string songPath, SongPlace place, EditorSettings editor)
    {
        var song = new EditorSong(TestSongs.FromAlphaTex(TwoTracks), songPath, place, [], []);
        string[] listed = [.. editor.PinnedSongs, .. editor.RecentSongs, .. editor.SongViews.Select(entry => entry.Path)];
        return OldPlaceFinder.FindFor(song, listed, songs, saves, lists);
    }

    [Fact]
    public void ASongMovedIntoASubfolder_TakesEverythingAlong_AndTheOldPathHasNothing()
    {
        string oldSong = Path.Combine(songs, SongName);
        string newFolder = Folder(Path.Combine("songs", "Drop D"));
        string newSong = FileIn(newFolder);
        string newAudio = FileIn(newFolder, "take.mp3");
        KeepFor(oldSong);
        Audio().Save(oldSong, Path.Combine(songs, "take.mp3"), 1.5);
        var editor = new EditorSettings { PinnedSongs = [oldSong], RecentSongs = [oldSong] };
        editor.SongViews.Add(new SongViewEntry { Path = oldSong, View = MusicViewKind.Roll });

        string? oldPlace = FindFor(newSong, SongPlace.SongsFolder, editor);
        Assert.NotNull(oldPlace);
        string line = OldPlaceFinder.TakeOver(editor, oldPlace, newSong, lists);

        Assert.Equal(OldPlaceFinder.TakenOverLine, line);
        Score score = Opened(newSong);
        Assert.Equal("Bass", Assert.Single(SongParts.Of(score)).Name);
        Assert.Equal(3, TrackColours.Of(score.Tracks[0]));
        Assert.Equal(88, TrackRanges.Custom(score.Tracks[0])!.High);
        Assert.Equal(new BackingAudioEntry(newAudio, 1.5), Audio().Load(newSong));
        Assert.Equal([newSong], editor.PinnedSongs);
        Assert.Equal([newSong], editor.RecentSongs);
        Assert.Equal(MusicViewKind.Roll, RollSongViews.ViewOf(editor, newSong));
        Assert.Null(RollSongViews.ViewOf(editor, oldSong));
        Score old = Opened(oldSong);
        Assert.Empty(SongParts.Of(old));
        Assert.Null(TrackColours.Of(old.Tracks[0]));
        Assert.Null(TrackRanges.Custom(old.Tracks[0]));
        Assert.Null(Audio().Load(oldSong));
    }

    [Fact]
    public void PartsAndColoursTakenOffAtTheNewPlace_DoNotComeBack()
    {
        string oldSong = Path.Combine(songs, SongName);
        string newSong = FileIn(Folder("elsewhere"));
        KeepFor(oldSong);
        var editor = new EditorSettings();
        OldPlaceFinder.TakeOver(editor, oldSong, newSong, lists);
        Score bare = TestSongs.FromAlphaTex(TwoTracks);
        Parts().Save(newSong, bare);
        Colours().Save(newSong, bare);
        Ranges().Save(newSong, bare);

        Assert.Null(FindFor(newSong, SongPlace.Elsewhere, editor));
    }

    [Fact]
    public void OnlyAPinAndAView_AreTakenOverWithoutTheLine()
    {
        string oldSong = Path.Combine(songs, SongName);
        string newSong = FileIn(Folder("elsewhere"));
        var editor = new EditorSettings { PinnedSongs = [oldSong] };

        string line = OldPlaceFinder.TakeOver(editor, oldSong, newSong, lists);

        Assert.Equal("", line);
        Assert.Equal([newSong], editor.PinnedSongs);
    }

    [Fact]
    public void AListThatCannotBeWritten_KeepsItsOldEntry_AndNothingIsSaidToBeTakenOver()
    {
        string oldSong = Path.Combine(songs, SongName);
        string newSong = FileIn(Folder("elsewhere"));
        Score score = TestSongs.FromAlphaTex(TwoTracks);
        TrackColours.Set(score.Tracks[0], 3);
        Colours().Save(oldSong, score);

        string line;
        using (File.Open(Path.Combine(lists, "track-colours.json"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            line = OldPlaceFinder.TakeOver(new EditorSettings(), oldSong, newSong, lists);
        }

        Assert.Equal("", line);
        Assert.Equal(3, TrackColours.Of(Opened(oldSong).Tracks[0]));
    }

    [Theory]
    [InlineData("take.mp3", false)]
    [InlineData("take.mp3", true)]
    public void ARecordingThatIsNotBesideTheSong_OrIsStillAtItsPlace_KeepsItsPath(string name, bool isStillThere)
    {
        string oldSong = Path.Combine(songs, SongName);
        string newSong = FileIn(Folder("elsewhere"));
        string audio = Path.Combine(songs, name);
        if (isStillThere)
        {
            FileIn(songs, name);
            FileIn(Path.GetDirectoryName(newSong)!, name);
        }

        Audio().Save(oldSong, audio, 2);

        OldPlaceFinder.TakeOver(new EditorSettings(), oldSong, newSong, lists);

        Assert.Equal(new BackingAudioEntry(audio, 2), Audio().Load(newSong));
    }

    [Fact]
    public void TheOldFileStillThere_NothingIsTaken()
    {
        string oldSong = FileIn(songs);
        string copy = FileIn(Folder("elsewhere"));

        Assert.Null(Find(copy, oldSong));
    }

    [Fact]
    public void TwoMissingSongsOfTheNameBelowTheSongsFolder_NothingIsTaken()
    {
        string newSong = FileIn(Folder("elsewhere"));

        Assert.Null(Find(newSong, Path.Combine(songs, "a", SongName), Path.Combine(songs, "b", SongName)));
    }

    [Fact]
    public void OfOneBelowTheSongsFolderAndOneElsewhere_TheOneBelowItIsTaken()
    {
        string newSong = FileIn(Folder("new"));
        string below = Path.Combine(songs, SongName);

        Assert.Equal(below, Find(newSong, Path.Combine(temp.Path, "other", SongName), below.ToUpperInvariant(), below),
            StringComparer.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("saves", "songs", false)]
    [InlineData("songs", "saves", false)]
    [InlineData("songs\\made", "songs", true)]
    [InlineData("songs", "songs\\made", true)]
    public void ASongOfTheSaveFolderAndOneOfAnotherFolder_DoNotTakeFromEachOther(string newFolder, string oldFolder, bool isSaveInside)
    {
        string saveFolder = isSaveInside ? Path.Combine(songs, "made") : saves;
        string newSong = FileIn(Folder(newFolder));
        string oldSong = Path.Combine(temp.Path, oldFolder, SongName);

        Assert.Null(OldPlaceFinder.Find(newSong, [oldSong], songs, saveFolder));
    }

    [Fact]
    public void AnOldDriveThatIsNotThere_NothingIsTaken()
    {
        string newSong = FileIn(songs);

        Assert.Null(OldPlaceFinder.Find(newSong, [@"Q:\Songs\band.gp"], songs, saves, driveIsThere: _ => false));
    }

    [Fact]
    public void AnEntryTheNewPathHas_Stays()
    {
        string newSong = FileIn(Folder("new"));

        Assert.Null(Find(newSong, Path.Combine(songs, SongName), newSong.ToUpperInvariant()));
    }

    [Fact]
    public void ANewSongAndATemporaryCopy_TakeNothing()
    {
        var editor = new EditorSettings { RecentSongs = [Path.Combine(songs, SongName)] };

        Assert.Null(FindFor("", SongPlace.New, editor));
        Assert.Null(FindFor(FileIn(Folder("phone")), SongPlace.TemporaryCopy, editor));
    }

    [Fact]
    public void ASearchThatFails_GivesNothingAndIsLogged_SoTheSongStillOpens()
    {
        var song = new EditorSong(TestSongs.FromAlphaTex(TwoTracks), FileIn(songs), SongPlace.SongsFolder, [], []);
        var logged = new List<Exception>();

        string? found = OldPlaceFinder.FindFor(song, ["C:\\a\0b.gp"], songs, saves, lists, (error, _) =>
        {
            logged.Add(error);
            return "";
        });

        Assert.Null(found);
        Assert.IsType<ArgumentException>(Assert.Single(logged));
    }

    [Fact]
    public void ATakeOverThatFails_SaysNothingAndIsLogged_SoTheSongIsStillShown()
    {
        var editor = new EditorSettings { RecentSongs = ["C:\\a\0b.gp"] };
        var logged = new List<Exception>();

        string line = OldPlaceFinder.TakeOver(editor, Path.Combine(songs, SongName), FileIn(saves), lists, (error, _) =>
        {
            logged.Add(error);
            return "";
        });

        Assert.Equal("", line);
        Assert.Single(logged);
    }

    [Fact]
    public void TheDiskIsAskedOnlyAboutSongsOfTheSameName()
    {
        string newSong = FileIn(Folder("new"));
        string oldSong = Path.Combine(songs, SongName);
        var asked = new List<string>();

        string? found = OldPlaceFinder.Find(newSong, [oldSong, Path.Combine(songs, "other.gp")], songs, saves, path =>
        {
            asked.Add(path);
            return false;
        });

        Assert.Equal(oldSong, found);
        Assert.Equal([oldSong], asked);
    }

    private static string SongOfUnclearKey(string folder)
    {
        string song = Path.Combine(folder, SongName);
        File.WriteAllBytes(song, TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(UnclearKey)));
        return song;
    }

    [Fact]
    public void APickedKey_IsFoundAfterAMoveAndForACopy_ButNotForOtherContent()
    {
        string song = SongOfUnclearKey(songs);
        var choice = new KeyChoice { File = SongName, Key = "G/Em", Stamp = KeyChoice.StampOf(song) };
        string moved = Path.Combine(Folder(Path.Combine("songs", "Drop D")), SongName);
        File.Copy(song, moved);

        Assert.Same(choice, KeyChoice.Find([choice], @"Drop D\band.gp", moved));
        // The same size with one other byte.
        byte[] changed = File.ReadAllBytes(moved);
        changed[^1] ^= 1;
        File.WriteAllBytes(moved, changed);
        Assert.Null(KeyChoice.Find([choice], @"Drop D\band.gp", moved));
    }

    [Fact]
    public void APickedKeyOfThePath_ComesFirstWhileItIsCurrent()
    {
        string song = SongOfUnclearKey(songs);
        string stamp = KeyChoice.StampOf(song);
        var other = new KeyChoice { File = "other.gp", Key = "G/Em", Stamp = stamp };
        var ofPath = new KeyChoice { File = SongName, Key = "D/Bm", Stamp = stamp };

        Assert.Same(ofPath, KeyChoice.Find([other, ofPath], SongName, song));
    }

    [Fact]
    public async Task ARun_MovesASongWithTheKeyPickedBeforeItWasMoved()
    {
        string input = Folder("in");
        string song = SongOfUnclearKey(Folder(Path.Combine("in", "Drop D")));
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        settings.Pitch.Mode = TransposeMode.ToKey;
        settings.Pitch.TargetKey = "D/Bm";
        string picked = KeyFinder.Find(TestSongs.FromAlphaTex(UnclearKey)).Candidates[0].Text;
        settings.Input.KeyChoices = [new KeyChoice { File = SongName, Key = picked, Stamp = KeyChoice.StampOf(song) }];

        var result = await new BatchProcessor().RunAsync(settings, true, null, CancellationToken.None);

        Assert.False(Assert.Single(result.Files).NeedsKeyChoice);
    }

    [Fact]
    public void TheWindow_LooksForTheOldPlaceBeforeTheSongIsShown_AndAsksCoreForThePickedKey()
    {
        string editor = AppSource.File("ViewModels", "EditorViewModel.cs");
        string read = AppSource.Method(editor, "private async Task ReadAndShow(");
        string shown = AppSource.Method(editor, "private void ShowRead(");

        Assert.Contains("await Task.Run(() => OldPlaceFinder.FindFor(result.Song, listedSongs, songsFolder, saveFolder))", read);
        Assert.InRange(shown.IndexOf("OldPlaceFinder.TakeOver(", StringComparison.Ordinal), 0, shown.IndexOf("Show(result);", StringComparison.Ordinal));
        Assert.Contains("KeyChoice.Find(Settings.KeyChoices", AppSource.File("ViewModels", "MainViewModel.Run.cs"));
    }
}
