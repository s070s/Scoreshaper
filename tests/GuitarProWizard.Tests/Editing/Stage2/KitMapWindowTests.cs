using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>The Kit map window (E2-0176, E2-0186..E2-0196, E2-0520..E2-0524): rows with a used count, no deleting a used piece, Standard kit, a preview on the staff, one undo step on OK.</summary>
[Collection(AlphaTabCollection.Name)]
public class KitMapWindowTests
{
    private const string Song = "\\title \"T\" . \\track \"G\" :4 0.6 r r r | \\track \"Drums\" \\instrument percussion :4 36 42 38 42 |";
    private const int DrumTrack = 1;
    private const int ClosedHiHat = 42;
    private const int Cowbell = 56;
    private const int Snare = 38;
    private const int MuteTriangle = 80;
    private const int StandardKitSize = 18;

    private static EditorScreen Open() => new(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));

    private static string NameOfSound(EditorScreen screen, int sound) =>
        KitMap.Read(screen.Score.Tracks[DrumTrack]).Single(piece => piece.Sound == sound).Name;

    [Fact]
    public void TheRows_AreTheKitInListOrder_WithTheUsedCountOfEachPiece()
    {
        var state = new KitMapWindowState(Open(), DrumTrack);

        Assert.Equal("Drums", state.TrackName);
        Assert.Equal(2, state.Rows.Single(row => row.Sound == ClosedHiHat).Used);
        Assert.Equal(1, state.Rows.Single(row => row.Sound == Snare).Used);
        Assert.Equal(1, state.Rows.Single(row => row.Sound == 36).Used);
    }

    [Fact]
    public void APieceWithHits_CannotBeDeleted_AndTheRefusalNamesTheCount_AnUnusedPieceCan()
    {
        var state = new KitMapWindowState(Open(), DrumTrack);
        Assert.True(state.Add(Cowbell).Success);
        int before = state.Rows.Count;

        var refused = state.Delete(state.Rows.Single(row => row.Sound == ClosedHiHat));
        var unused = state.Rows.First(row => row.Used == 0);
        var allowed = state.Delete(unused);

        Assert.False(refused.Success);
        Assert.Contains("2 hits", refused.Message);
        Assert.True(allowed.Success);
        Assert.Equal(before - 1, state.Rows.Count);
    }

    [Fact]
    public void AddingAPiece_TakesTheGeneralMidiName_AndRefusesANumberThatIsUsed()
    {
        var state = new KitMapWindowState(Open(), DrumTrack);

        var added = state.Add(Cowbell);
        var clash = state.Add(Snare);

        Assert.True(added.Success);
        Assert.Equal("Cowbell", state.Rows[^1].Name);
        Assert.False(clash.Success);
        Assert.Contains(state.Rows.Single(row => row.Sound == Snare).Name, clash.Message);
    }

    [Fact]
    public void StandardKit_GivesThe18Pieces_AndKeepsAUsedPieceThatIsNotInIt()
    {
        var screen = Open();
        var state = new KitMapWindowState(screen, DrumTrack);
        state.Rows.Single(row => row.Sound == Snare).Name = "Mine";

        state.UseStandardKit();

        Assert.Equal(StandardKitSize, state.Rows.Count);
        Assert.Equal("Snare", state.Rows.Single(row => row.Sound == Snare).Name);
        Assert.Equal(1, state.Rows.Single(row => row.Sound == Snare).Used);
    }

    [Fact]
    public void WhileTheWindowIsOpen_TheStaffShowsTheChange_CancelTakesItBack_AndOkIsOneUndoStep()
    {
        var screen = Open();
        int stepsBefore = screen.History.UndoSteps;
        var state = new KitMapWindowState(screen, DrumTrack);
        state.Rows.Single(row => row.Sound == Snare).Name = "Rim";
        state.Rows.Single(row => row.Sound == Snare).HeadWords = "Circled x";

        Assert.Equal("", state.Show());
        Assert.Equal("Rim", NameOfSound(screen, Snare));
        state.Cancel();
        Assert.Equal("Snare", NameOfSound(screen, Snare));
        Assert.Equal(stepsBefore, screen.History.UndoSteps);

        Assert.Equal("", state.Show());
        Assert.True(state.Commit().Success);
        Assert.Equal(stepsBefore + 1, screen.History.UndoSteps);
        Assert.Equal("Rim", NameOfSound(screen, Snare));
        screen.History.Undo();
        Assert.Equal("Snare", NameOfSound(screen, Snare));
    }

    [Fact]
    public void ARowOnAUsedNumber_ShowsNothingAndIsRefusedOnOk_NamingBothPieces()
    {
        var screen = Open();
        var state = new KitMapWindowState(screen, DrumTrack);
        Assert.True(state.Add(Cowbell).Success);
        state.Rows.Single(row => row.Sound == Cowbell).Sound = Snare;

        string problem = state.Show();
        var result = state.Commit();

        Assert.Contains("Snare", problem);
        Assert.False(result.Success);
        Assert.DoesNotContain(KitMap.Read(screen.Score.Tracks[DrumTrack]), piece => piece.Sound == Cowbell);
    }

    [Fact]
    public void TheTrackMenu_HasKitMapOnADrumTrackOnly_AndOkRunsTheChange()
    {
        var screen = Open();
        var toolbar = new EditorToolbar(screen);
        KitMapWindowState? shown = null;
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar), null, null, null, state =>
        {
            shown = state;
            state.Rows.Single(row => row.Sound == Snare).Name = "Rim";
            return true;
        });

        Assert.Null(menu.TrackEntry(EditorMenuBar.KitMapLine));
        screen.Cursor.GoToTrack(DrumTrack);
        var entry = menu.TrackEntry(EditorMenuBar.KitMapLine)!;
        var result = entry.Run!();

        Assert.True(result.Success, result.Message);
        Assert.NotNull(shown);
        Assert.Equal("Rim", NameOfSound(screen, Snare));
    }

    [Fact]
    public void ThePaneAndDetailsNames_FollowTheKitMap_AndAPieceOutsideTheStandardKitComesAfterIt()
    {
        var screen = Open();
        var state = new KitMapWindowState(screen, DrumTrack);
        state.Rows.Single(row => row.Sound == Snare).Name = "Rim";
        Assert.True(state.Add(MuteTriangle).Success);
        var committed = state.Commit();
        Assert.True(committed.Success, committed.Message);
        var staff = screen.Score.Tracks[DrumTrack].Staves[0];

        var pieces = DrumKit.PiecesOf(staff);

        Assert.Contains(new DrumPiece("Rim", Snare), pieces);
        Assert.Equal("Rim", DrumKit.NameOf(staff, Snare));
        Assert.Equal(MuteTriangle, pieces[^1].Sound);
    }
}
