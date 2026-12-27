using GuitarProWizard.Core.Music;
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

    private const int Kick = 36;
    private const int OpenHiHat = 46;
    private const int HalfOpenHiHat = 92;
    private static readonly int[] KickHatSnareHat = [Kick, ClosedHiHat, Snare, ClosedHiHat];

    /// <summary>A song with a drum track as Add track makes it (the whole standard drum list), one hit in each of its first bars.</summary>
    internal static EditorScreen OpenNewDrums(params int[] sounds)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 0.6 r r r | r r r r | r r r r | r r r r |");
        Assert.True(new AddTrackCommand(InstrumentFamily.Drums, 0, "Drums").Apply(score).Success);
        for (int bar = 0; bar < sounds.Length; bar++)
        {
            Assert.True(new AddDrumHitCommand(new BeatPosition(DrumTrack, 0, bar, 0, 0), sounds[bar]).Apply(score).Success);
        }

        return new(new EditorSong(score, "", SongPlace.New, [], []));
    }

    /// <summary>Every hit of the drum track, in bar order, as the id and the number of the drum it plays.</summary>
    internal static List<(int Id, int Sound)> Hits(Score score) =>
        [.. score.Tracks[DrumTrack].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).Select(note =>
        {
            var drum = score.Tracks[DrumTrack].PercussionArticulations[(int)note.PercussionArticulation];
            return ((int)drum.Id, (int)drum.OutputMidiNumber);
        })];

    internal static int PlaceOfDrum(EditorScreen screen, int id) =>
        screen.Score.Tracks[DrumTrack].PercussionArticulations.ToList().FindIndex(drum => (int)drum.Id == id);

    internal static void PointHitAt(EditorScreen screen, int bar, int id) =>
        screen.Score.Tracks[DrumTrack].Staves[0].Bars[bar].Voices[0].Beats[0].Notes[0].PercussionArticulation = PlaceOfDrum(screen, id);

    [Fact]
    public void ANewDrumTrack_OkWithoutAChange_IsNotRefused_AndMakesNoUndoStep()
    {
        var screen = OpenNewDrums(KickHatSnareHat);
        int stepsBefore = screen.History.UndoSteps;
        var state = new KitMapWindowState(screen, DrumTrack);

        Assert.Equal("", state.Problem);
        Assert.Equal("", state.Show());
        var committed = state.Commit();

        Assert.True(committed.Success, committed.Message);
        Assert.Equal(stepsBefore, screen.History.UndoSteps);
    }

    [Fact]
    public void ANewDrumTrack_OneDrumRenamed_IsKept_AndUndoGivesTheOldSong()
    {
        var screen = OpenNewDrums(KickHatSnareHat);
        var before = EditTestHelper.SavedContent(screen.Score);
        var state = new KitMapWindowState(screen, DrumTrack);
        state.Rows.First(row => row.Sound == Snare).Name = "Rim";

        Assert.Equal("", state.Show());
        var committed = state.Commit();

        Assert.True(committed.Success, committed.Message);
        Assert.Contains(KitMap.Read(screen.Score.Tracks[DrumTrack]), piece => piece.Name == "Rim");
        screen.History.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void StandardKit_WithAHalfOpenHit_IsAccepted_AndTheHitStaysHalfOpen()
    {
        var screen = OpenNewDrums(KickHatSnareHat);
        PointHitAt(screen, 1, HalfOpenHiHat);
        var state = new KitMapWindowState(screen, DrumTrack);

        state.UseStandardKit();
        Assert.Equal("", state.Show());
        var committed = state.Commit();

        Assert.True(committed.Success, committed.Message);
        Assert.Equal([(Kick, Kick), (HalfOpenHiHat, OpenHiHat), (Snare, Snare), (ClosedHiHat, ClosedHiHat)], Hits(screen.Score));
    }

    [Fact]
    public void ANewDrumTrack_ADrumMovedToTheNumberOfAnother_IsStillRefused()
    {
        var state = new KitMapWindowState(OpenNewDrums(KickHatSnareHat), DrumTrack);
        state.Rows.First(row => row.Sound == Cowbell).Sound = Kick;

        var committed = state.Commit();

        Assert.False(committed.Success);
        Assert.Contains($"MIDI number {Kick}", committed.Message);
    }

    [Fact]
    public void OpenAndHalfOpenHiHat_MayShareAChangedNumber_AndTheirIdsStayAfterASave()
    {
        var screen = OpenNewDrums(ClosedHiHat, OpenHiHat, OpenHiHat);
        PointHitAt(screen, 2, HalfOpenHiHat);
        var state = new KitMapWindowState(screen, DrumTrack);
        state.Rows.Single(row => row.Source == PlaceOfDrum(screen, ClosedHiHat)).Sound = 22;
        state.Rows.Single(row => row.Source == PlaceOfDrum(screen, OpenHiHat)).Sound = 26;
        state.Rows.Single(row => row.Source == PlaceOfDrum(screen, HalfOpenHiHat)).Sound = 26;

        var committed = state.Commit();

        Assert.True(committed.Success, committed.Message);
        Assert.Equal([(ClosedHiHat, 22), (OpenHiHat, 26), (HalfOpenHiHat, 26)], Hits(TestSongs.RoundTrip(screen.Score)));
    }

    [Fact]
    public void StandardKit_PressedASecondTime_KeepsEveryHit()
    {
        var screen = OpenNewDrums(KickHatSnareHat);
        var hits = Hits(screen.Score);
        var state = new KitMapWindowState(screen, DrumTrack);

        state.UseStandardKit();
        Assert.Equal("", state.Show());
        state.UseStandardKit();
        var committed = state.Commit();

        Assert.True(committed.Success, committed.Message);
        Assert.Equal(hits, Hits(screen.Score));
    }

    [Fact]
    public void StandardKit_AgainAfterADeletedDrum_KeepsEveryHit_AndCancelGivesTheOldSongBack()
    {
        var screen = OpenNewDrums(KickHatSnareHat);
        var hits = Hits(screen.Score);
        var before = EditTestHelper.SavedContent(screen.Score);
        var state = new KitMapWindowState(screen, DrumTrack);

        state.UseStandardKit();
        Assert.Equal("", state.Show());
        Assert.True(state.Delete(state.Rows.First(row => row.Used == 0)).Success);
        Assert.Equal("", state.Show());
        state.UseStandardKit();
        Assert.Equal("", state.Show());
        Assert.Equal(hits, Hits(screen.Score));
        state.Cancel();

        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Cancel_LeavesAStepMadeAfterTheShownKit()
    {
        var screen = Open();
        var state = new KitMapWindowState(screen, DrumTrack);
        state.Add(Cowbell);
        Assert.Equal("", state.Show());
        screen.Apply(new InsertBarsCommand(0, 1));

        state.Cancel();

        Assert.Equal(2, screen.Score.MasterBars.Count);
        Assert.Equal(2, screen.History.UndoSteps);
    }

    [Fact]
    public void TheKitMapLine_FinishesWhatIsWaiting_BeforeTheWindowReadsTheKit()
    {
        using var folder = new TempFolder("kitbefore");
        var screen = Open();
        screen.ActiveTrack = DrumTrack;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null)
        {
            // What a finished take does: it adds hits, which the window's used counts must hold.
            BeforeTrial = () => screen.Apply(new InsertBarsCommand(0, 1)),
        };
        int barsInWindow = 0;
        var toolbar = new EditorToolbar(screen);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar), tools: runner, showKitMap: _ =>
        {
            barsInWindow = screen.Score.MasterBars.Count;
            return false;
        });

        menu.Items(MenuTarget.Track).Single(entry => entry.Label == EditorMenuBar.KitMapLine).Run!();

        Assert.Equal(2, barsInWindow);
    }

    [Theory]
    [InlineData("MIDI number", "Type the MIDI number as a whole number from 0 to 127.")]
    [InlineData("Staff line", "Type the staff line as a whole number from 0 to 12.")]
    public void NumberNeeded_SaysWhichNumberTheCellNeeds(string column, string sentence) => Assert.Equal(sentence, KitMapWindowState.NumberNeeded(column));

    private const int ChineseCymbal = 52;
    private const int MuteHighConga = 62;
    private const int Bongo = 61;
    private static readonly int[] PercussionExtras = [58, 69, 75];

    private static Staff DrumStaff(Score score) => score.Tracks[DrumTrack].Staves[0];

    [Fact]
    public void VibraslapCabasaAndClaves_AddedToTheStandardKit_HaveTheirButtons()
    {
        var screen = OpenNewDrums(KickHatSnareHat);
        var state = new KitMapWindowState(screen, DrumTrack);
        state.UseStandardKit();
        Assert.All(PercussionExtras, sound => Assert.True(state.Add(sound).Success));
        var committed = state.Commit();
        Assert.True(committed.Success, committed.Message);

        var pieces = DrumKit.PiecesOf(DrumStaff(screen.Score));

        Assert.Equal(StandardKitSize + 3, pieces.Count);
        Assert.Contains(new DrumPiece("Vibraslap", 58), pieces);
        Assert.Contains(new DrumPiece("Cabasa", 69), pieces);
        Assert.Contains(new DrumPiece("Claves", 75), pieces);
    }

    [Fact]
    public void TheChineseCymbalNamedChina_HasAButtonCalledChina_AlsoAfterASaveAndReopening()
    {
        var screen = OpenNewDrums(KickHatSnareHat);
        var state = new KitMapWindowState(screen, DrumTrack);
        state.UseStandardKit();
        Assert.True(state.Add(ChineseCymbal).Success);
        state.Rows[^1].Name = "China";
        var committed = state.Commit();
        Assert.True(committed.Success, committed.Message);

        Assert.Contains(new DrumPiece("China", ChineseCymbal), DrumKit.PiecesOf(DrumStaff(screen.Score)));
        Assert.Contains(new DrumPiece("China", ChineseCymbal), DrumKit.PiecesOf(DrumStaff(TestSongs.RoundTrip(screen.Score))));
    }

    [Fact]
    public void AUsedDrumLeftAsOffered_KeepsItsName_InTheShortList()
    {
        var screen = OpenNewDrums(MuteHighConga);
        var state = new KitMapWindowState(screen, DrumTrack);
        state.UseStandardKit();
        var committed = state.Commit();
        Assert.True(committed.Success, committed.Message);

        Assert.Contains(new DrumPiece("Mute high conga", MuteHighConga), DrumKit.PiecesOf(DrumStaff(screen.Score)));
    }

    [Fact]
    public void TheBuiltInList_ShowsThe18Pieces_AlsoWithANumberMissingOrADrumDeleted()
    {
        var screen = OpenNewDrums();
        var list = screen.Score.Tracks[DrumTrack].PercussionArticulations;
        Assert.Equal(StandardKitSize, DrumKit.PiecesOf(DrumStaff(screen.Score)).Count);

        // A new drum takes the place in the list: the drum itself is alphaTab's shared one.
        var drum = list.First(entry => (int)entry.OutputMidiNumber == MuteHighConga);
        list[list.IndexOf(drum)] = new InstrumentArticulation { Id = drum.Id, ElementType = drum.ElementType, StaffLine = drum.StaffLine, OutputMidiNumber = Bongo };
        Assert.Equal(StandardKitSize, DrumKit.PiecesOf(DrumStaff(screen.Score)).Count);

        list.RemoveAt(list.Count - 1);
        Assert.Equal(StandardKitSize, DrumKit.PiecesOf(DrumStaff(screen.Score)).Count);
    }

    [Fact]
    public void ABuiltInWordTypedInTheBuiltInList_IsAnsweredOnOk_AndTheSongStaysAsItWas()
    {
        var screen = OpenNewDrums(KickHatSnareHat);
        var before = EditTestHelper.SavedContent(screen.Score);
        var state = new KitMapWindowState(screen, DrumTrack);
        state.Rows.First(row => row.Sound == ChineseCymbal).Name = "China";

        var result = state.Commit();

        Assert.False(result.Success);
        Assert.Equal("China is the built-in name of this drum, so it gets no button. Add a word, such as China cymbal.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Cancel_LeavesTheCursorInABarWithoutHits()
    {
        var screen = OpenNewDrums(Snare);
        screen.Cursor.GoToTrack(DrumTrack);
        screen.Cursor.GoToBar(2);
        var state = new KitMapWindowState(screen, DrumTrack);
        state.Rows.First(row => row.Sound == Snare && row.Used > 0).Name = "Rim";
        Assert.Equal("", state.Show());

        state.Cancel();

        Assert.Equal((DrumTrack, 2), (screen.Cursor.Track, screen.Cursor.Bar));
    }
}
