using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>Saved kits (E2-0181..E2-0185): "Save as my kit" and "Load kit" keep one file, kits.json; a loaded kit remaps the song's hits by name and lists what has no place.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class KitSaveTests : IDisposable
{
    private const string Song = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 42 |";
    private const int Snare = 38;
    private const int ElectricSnare = 40;
    private const int ClosedHiHat = 42;

    private readonly TempFolder folder = new("kitsave");
    private readonly KitStore previous = KitStore.Default;

    public KitSaveTests() => KitStore.Default = new KitStore(folder.Path);

    public void Dispose()
    {
        KitStore.Default = previous;
        folder.Dispose();
    }

    private static EditorScreen Open() => new(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));

    private static List<int> HitSounds(EditorScreen screen) =>
        [.. screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat => MusicReader.SoundingPitch(beat.Notes[0]))];

    [Fact]
    public void ASavedKit_IsKeptInOneFile_AndFoundAgainByAnotherStore_AnyLetterCase()
    {
        var state = new KitMapWindowState(Open(), 0);
        state.Rows.Single(row => row.Sound == Snare).Head = KitHead.Diamond;

        Assert.True(state.SaveAs("My kit").Success);
        var reopened = new KitStore(folder.Path);

        Assert.True(File.Exists(Path.Combine(folder.Path, "kits.json")));
        Assert.Equal(["My kit"], reopened.Names);
        Assert.Equal(KitHead.Diamond, reopened.Find("my KIT")!.Single(piece => piece.Sound == Snare).Head);
        Assert.True(KitMapWindowState.IsSaved("my kit"));
    }

    [Fact]
    public void SavingNeedsAName_AndAKitThatHoldsUp_AndDeletingNeedsAKitThatIsThere()
    {
        var state = new KitMapWindowState(Open(), 0);

        Assert.False(state.SaveAs("  ").Success);
        state.Rows.Add(new KitRow(new KitPiece("Twin", Snare, 3, KitHead.Normal), 0));
        var clash = state.SaveAs("Bad");
        Assert.False(clash.Success);
        Assert.Contains("Twin", clash.Message);
        Assert.Empty(KitMapWindowState.SavedKits);
        Assert.False(KitMapWindowState.DeleteSaved("Nothing").Success);
    }

    [Fact]
    public void ADeletedKit_IsGoneFromTheFile()
    {
        var state = new KitMapWindowState(Open(), 0);
        Assert.True(state.SaveAs("Gone soon").Success);

        Assert.True(KitMapWindowState.DeleteSaved("Gone soon").Success);

        Assert.Empty(new KitStore(folder.Path).Names);
    }

    [Fact]
    public void AFileThatCannotBeRead_MeansNoSavedKits()
    {
        File.WriteAllText(Path.Combine(folder.Path, "kits.json"), "{ not json");

        Assert.Empty(new KitStore(folder.Path).Names);
    }

    [Fact]
    public void LoadingAKit_RemapsTheHitsByName_ListsTheDrumsWithoutAPlace_AndKeepsThemAsTheyAre()
    {
        var screen = Open();
        Assert.True(KitStore.Default.Save("Rock", [new KitPiece("snare", ElectricSnare, 5, KitHead.CircledX), new KitPiece("Kick", 35, 9, KitHead.Normal)]).Length == 0);

        var state = new KitMapWindowState(screen, 0);
        var result = state.Load("Rock");

        Assert.True(result.Success);
        Assert.Contains("Closed hi-hat (2 hits)", result.Message);
        Assert.DoesNotContain("Kick", result.Message);
        Assert.Equal(["snare", "Kick", "Closed hi-hat"], state.Rows.Select(row => row.Name));
        Assert.True(state.Commit().Success);
        Assert.Equal([35, ClosedHiHat, ElectricSnare, ClosedHiHat], HitSounds(screen));
    }

    [Fact]
    public void LoadingAKitThatIsNotThere_IsRefused()
    {
        var state = new KitMapWindowState(Open(), 0);

        var result = state.Load("Nope");

        Assert.False(result.Success);
        Assert.Contains("Nope", result.Message);
    }

    [Fact]
    public void AKitOfANewDrumTrack_IsSavedWhole_AndLoadsIntoAnotherSong_HalfOpenHitsStayingHalfOpen()
    {
        const int HalfOpenHiHat = 92;
        const int OpenHiHat = 46;
        var source = new KitMapWindowState(KitMapWindowTests.OpenNewDrums(), 1);
        source.Rows.First(row => row.Sound == Snare).Head = KitHead.Diamond;

        var saved = source.SaveAs("Full");

        Assert.True(saved.Success, saved.Message);
        Assert.Equal(source.Rows.Count, new KitStore(folder.Path).Find("Full")!.Count);

        KitStore.Default = new KitStore(folder.Path);
        var screen = KitMapWindowTests.OpenNewDrums(OpenHiHat);
        KitMapWindowTests.PointHitAt(screen, 0, HalfOpenHiHat);
        var state = new KitMapWindowState(screen, 1);
        var loaded = state.Load("Full");
        var committed = state.Commit();

        Assert.True(loaded.Success, loaded.Message);
        Assert.True(committed.Success, committed.Message);
        Assert.Equal([(HalfOpenHiHat, OpenHiHat)], KitMapWindowTests.Hits(screen.Score));
    }

    [Fact]
    public void AKitsFileWithoutDrumIds_IsStillRead()
    {
        File.WriteAllText(Path.Combine(folder.Path, "kits.json"), "{\"version\":1,\"kits\":{\"Old\":[{\"name\":\"Kick\",\"sound\":36,\"line\":9,\"head\":\"Normal\"}]}}");

        var pieces = new KitStore(folder.Path).Find("Old")!;

        Assert.Equal(36, Assert.Single(pieces).Sound);
    }


    [Fact]
    public void ALoadedKit_GivesItsOpenHiHatAndRide_ToTheDrumsThatHaveTheHits()
    {
        const int HalfOpenHiHat = 92;
        const int OpenHiHat = 46;
        const int Ride = 51;
        const int NewOpenHiHat = 26;
        const int NewRide = 72;
        Assert.Equal("", KitStore.Default.Save("Pads", [new KitPiece("Open hi-hat", NewOpenHiHat, 1, KitHead.X), new KitPiece("Ride", NewRide, 2, KitHead.X)]));
        var screen = KitMapWindowTests.OpenNewDrums(OpenHiHat, Ride, OpenHiHat);
        KitMapWindowTests.PointHitAt(screen, 2, HalfOpenHiHat);
        var state = new KitMapWindowState(screen, 1);

        var loaded = state.Load("Pads");
        var committed = state.Commit();

        Assert.True(loaded.Success, loaded.Message);
        Assert.True(committed.Success, committed.Message);
        Assert.Equal([(OpenHiHat, NewOpenHiHat), (Ride, NewRide), (HalfOpenHiHat, OpenHiHat)], KitMapWindowTests.Hits(screen.Score));
    }
}
