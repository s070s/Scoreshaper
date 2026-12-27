using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// SS-PR-S1-22: the roll stays in step with the Editor (FR-A31, L09, T01 to T20): when the model is read again, how little it reads, how the shared selection and
/// the cursor map between the two views, and what bar inserts and deletes do to the selection and the roll's time selection.
/// </summary>
public class PianoRollSyncTests
{
    private const int Quarter = 960;
    private const int BarTicks = 3840;
    private const int MiddleE = 52;
    private const int LowestString = 1;
    private const string Header = "\\title \"T\" . ";
    private const string TwoTracks =
        "\\track \"A\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | 7.6 7.6 7.6 7.6 | 9.6 9.6 9.6 9.6 | "
        + "\\track \"B\" :4 0.5 0.5 0.5 0.5 | 2.5 2.5 2.5 2.5 | 3.5 3.5 3.5 3.5 | 5.5 5.5 5.5 5.5 |";

    private sealed class Rig : IDisposable
    {
        public Rig(string song = TwoTracks, AudioCheck? check = null)
        {
            Screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Header + song), "", SongPlace.New, [], [], check));
            Sync = new RollSync(Screen);
        }

        public EditorScreen Screen { get; }

        public RollSync Sync { get; }

        public RollModel Model => Sync.Model!;

        public Score Score => Screen.Score;

        public void Dispose()
        {
            Sync.Dispose();
            Screen.Dispose();
        }

        public Note NoteAt(int bar, int beat, int stringNumber = LowestString, int track = 0) =>
            Score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes.First(note => (int)note.String == stringNumber);

        public Beat BeatAt(int bar, int beat, int track = 0) => Score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

        public static SelectedItem ItemAt(int bar, int beat, int stringNumber = LowestString, int track = 0) =>
            new(new BeatPosition(track, 0, bar, 0, beat), stringNumber);

        public EditResult Run(IEditCommand command) => Sync.Run(() => Screen.Apply(command));

        public bool ModelIsCurrent() =>
            RollKeyEdits.EditedNotes(Model).SequenceEqual(RollKeyEdits.EditedNotes(RollModel.Build(Score, Screen.ActiveTrack, 0)))
            && Model.Time.BarCount == Score.MasterBars.Count;

        public Note? NoteOfItem(SelectedItem item)
        {
            var beat = Score.Tracks[item.Position.Track].Staves[item.Position.Staff].Bars.ElementAtOrDefault(item.Position.Bar)?.Voices[0].Beats.ElementAtOrDefault(item.Position.Beat);
            return beat?.Notes.FirstOrDefault(note => (int)note.String == item.NoteKey);
        }
    }

    private static RollChangeCommand Add(long start) =>
        new(0, 0, 0, [], [new RollNoteChange(start, Quarter, Quarter, MiddleE)], "Add note", 240);

    // ----- The cursor behind the last note -----

    private const string OneBar = "\\track \"A\" :4 0.6 2.6 3.6 0.6 |";

    private static Rig AtTheEnd(string song = OneBar, bool isDrumStaff = false)
    {
        var rig = new Rig(song);
        // As the window does it: the cursor follows the notes a key of the roll adds.
        rig.Screen.RollSync = rig.Sync;
        rig.Screen.Cursor.MoveToBeat(rig.BeatAt(0, 3));
        rig.Screen.Cursor.NextBeat();
        Assert.True(rig.Screen.Cursor.IsAtEnd);
        return rig;
    }

    private static RollKeyContext Context(bool isDrumStaff = false) => new(0, 0, 0, isDrumStaff, Quarter / 2, false);

    private static void Enter(Rig rig, RollKeyEdit edit)
    {
        var command = Assert.IsType<RollChangeCommand>(edit.Command);
        var result = rig.Run(command);
        Assert.True(result.Success, result.Message);
        RollKeyFollow.Follow(rig.Screen, command.Placed, isPlaying: false);
    }

    [Fact]
    public void TheCursorBehindTheLastNote_IsTheEndOfTheSongInTheRoll()
    {
        using var rig = AtTheEnd();

        Assert.Equal(BarTicks, rig.Sync.CursorTick());
    }

    [Fact]
    public void AChordEnteredThere_GoesToBeatOneOfANewBar_AndUndoTakesTheBarAway()
    {
        using var rig = AtTheEnd();

        var edit = RollStepEntry.EnterChord(rig.Model, Context(), rig.Sync.CursorTick(), [60, 64], 90);
        Assert.True(rig.Run(edit.Command!).Success);

        Assert.Equal(2, rig.Score.MasterBars.Count);
        Assert.Equal(2, rig.BeatAt(1, 0).Notes.Count);
        Assert.True(rig.Sync.Run(rig.Screen.Undo).Success);
        Assert.Single(rig.Score.MasterBars);
    }

    [Fact]
    public void TheInsertKeyTwiceThere_AddsOneBar_AndTheSecondPressSaysTheNoteIsThere()
    {
        using var rig = AtTheEnd();

        Enter(rig, RollKeyEdits.InsertAtCursor(rig.Model, Context(), rig.Sync.CursorTick(), rig.Screen.Cursor, Quarter));
        var second = RollKeyEdits.InsertAtCursor(rig.Model, Context(), rig.Sync.CursorTick(), rig.Screen.Cursor, Quarter);

        Assert.Equal(2, rig.Score.MasterBars.Count);
        Assert.Equal(BarTicks, rig.Sync.CursorTick());
        Assert.Null(second.Command);
        Assert.Equal("There is already a note here.", second.Message);
    }

    [Fact]
    public void TwoDrumPadsThere_MakeOneChordOnBeatOneOfOneNewBar()
    {
        using var rig = AtTheEnd("\\track \"Drums\" \\instrument percussion :4 36 38 42 49 |");
        var context = Context(isDrumStaff: true) with { DrumRows = RollDrumRows.Build(rig.Score.Tracks[0].Staves[0], rig.Model) };

        Enter(rig, RollKeyEdits.Insert(rig.Model, context, rig.Sync.CursorTick(), 36, Quarter));
        Enter(rig, RollKeyEdits.Insert(rig.Model, context, rig.Sync.CursorTick(), 38, Quarter));

        Assert.Equal(2, rig.Score.MasterBars.Count);
        Assert.Equal(2, rig.BeatAt(1, 0).Notes.Count);
    }

    [Fact]
    public void APasteThere_AddsABar_AndASecondOneGoesOnBehindIt()
    {
        using var rig = AtTheEnd();
        var clipboard = RollOperations.Copy(rig.Score, rig.Model, [Rig.ItemAt(0, 0)]);

        for (int paste = 0; paste < 2; paste++)
        {
            var made = RollOperations.PasteAt(rig.Model, clipboard, rig.Sync.CursorTick());
            Assert.False(made.IsRefused, made.Refusal);
            Assert.True(rig.Run(made.Command!).Success);
        }

        Assert.Equal(3, rig.Score.MasterBars.Count);
        Assert.Single(rig.BeatAt(1, 0).Notes);
        Assert.Single(rig.BeatAt(2, 0).Notes);
    }

    [Fact]
    public void WithTheCursorInsideTheSong_ThePlaceStaysItsBeat()
    {
        using var rig = new Rig(OneBar);
        rig.Screen.Cursor.MoveToBeat(rig.BeatAt(0, 3));

        Assert.Equal(3 * Quarter, rig.Sync.CursorTick());
    }

    // ----- When the model is read again (FR-T06, T07, T19, A31, song reload) -----

    [Fact]
    public void TheModelIsBuiltAtOnce_AndNothingIsReadAgainWhileNothingChanged()
    {
        using var rig = new Rig();

        Assert.True(rig.ModelIsCurrent());
        Assert.Equal(RollRefreshKind.Unchanged, rig.Sync.Refresh().Kind);
        Assert.False(rig.Sync.Refresh().NeedsPaint);
    }

    [Fact]
    public void OneRollEdit_ReadsOnlyItsChangedBars()
    {
        using var rig = new Rig();
        var untouched = rig.Model.NotesInBar(3);

        var result = rig.Run(Add(2 * BarTicks));
        var refresh = rig.Sync.Refresh();

        Assert.True(result.Success, result.Message);
        Assert.Equal(RollRefreshKind.Bars, refresh.Kind);
        Assert.True(refresh.NeedsPaint);
        Assert.Contains(2, refresh.Bars);
        Assert.DoesNotContain(3, refresh.Bars);
        Assert.Same(untouched, rig.Model.NotesInBar(3));
        Assert.True(rig.ModelIsCurrent());
        Assert.Equal(RollRefreshKind.Unchanged, rig.Sync.Refresh().Kind);
    }

    [Fact]
    public void UndoAndRedo_FromEitherView_ReadTheTrackAgain_AndShareOneHistory()
    {
        using var rig = new Rig();
        Assert.True(rig.Run(Add(2 * BarTicks)).Success);
        rig.Sync.Refresh();
        var selection = new Selection();
        selection.SelectNote(rig.NoteAt(0, 0));
        Assert.True(rig.Screen.Apply(new TransposeSelectionCommand(selection.Items, 2)).Success);
        Assert.Equal(2, rig.Screen.History.UndoSteps);

        Assert.Equal(RollRefreshKind.Whole, rig.Sync.Refresh().Kind);
        Assert.True(rig.ModelIsCurrent());
        Assert.Equal(42, RollKeyEdits.EditedNotes(rig.Model)[0].Pitch);

        Assert.True(rig.Sync.Run(rig.Screen.Undo).Success);
        Assert.Equal(RollRefreshKind.Whole, rig.Sync.Refresh().Kind);
        Assert.Equal(40, RollKeyEdits.EditedNotes(rig.Model)[0].Pitch);
        Assert.True(rig.ModelIsCurrent());

        Assert.True(rig.Sync.Run(rig.Screen.Undo).Success);
        Assert.Equal(RollRefreshKind.Whole, rig.Sync.Refresh().Kind);
        Assert.Equal(16, rig.Model.NoteCount);
        Assert.True(rig.ModelIsCurrent());

        Assert.True(rig.Sync.Run(rig.Screen.Redo).Success);
        Assert.True(rig.Sync.Refresh().NeedsPaint);
        Assert.Equal(17, rig.Model.NoteCount);
        Assert.True(rig.ModelIsCurrent());
    }

    [Fact]
    public void AnEditThatBypassesRun_IsStillSeen_AndReadsTheWholeTrack()
    {
        using var rig = new Rig();
        var selection = new Selection();
        selection.SelectNote(rig.NoteAt(1, 0));

        Assert.True(rig.Screen.Apply(new TransposeSelectionCommand(selection.Items, -3)).Success);

        Assert.Equal(RollRefreshKind.Whole, rig.Sync.Refresh().Kind);
        Assert.True(rig.ModelIsCurrent());
    }

    [Fact]
    public void ARefusedRollEdit_ChangesNothing_ReadsNothing_AndSaysWhy()
    {
        using var rig = new Rig();

        var result = rig.Run(new RollChangeCommand(0, 0, 0, [], [new RollNoteChange(0, Quarter, Quarter, 200)], "Add note", 240));

        Assert.False(result.Success);
        Assert.NotEqual("", result.Message);
        Assert.Equal(0, rig.Screen.History.UndoSteps);
        Assert.Equal(RollRefreshKind.Unchanged, rig.Sync.Refresh().Kind);
    }

    [Fact]
    public void ANoteOutsideTheTracksRange_GivesTheScoresWarning_AlsoFromTheRoll()
    {
        using var rig = new Rig();
        TrackRanges.Set(rig.Score.Tracks[0], new PitchRange(40, 60));
        var selection = new Selection();
        selection.SelectNote(rig.NoteAt(0, 0));

        var fromRoll = rig.Run(new RollChangeCommand(0, 0, 0, [], [new RollNoteChange(2 * BarTicks, Quarter, Quarter, 80)], "Add note", 240));
        var fromScore = rig.Screen.Apply(new TransposeSelectionCommand(selection.Items, 40));

        Assert.StartsWith("Warning: 1 note is outside the range of A (E2 to C4): bar 3, beat 1.", fromRoll.Message);
        Assert.StartsWith("Warning: 1 note is outside the range of A (E2 to C4): bar 1, beat 1.", fromScore.Message);
    }

    [Fact]
    public void ATrackSwitch_FromTheDropDownOrTheTrackKeys_ReadsTheOtherTrack()
    {
        using var rig = new Rig();
        Assert.Equal(40, RollKeyEdits.EditedNotes(rig.Model)[0].Pitch);

        rig.Screen.Cursor.NextTrack();
        var refresh = rig.Sync.Refresh();

        Assert.Equal(RollRefreshKind.Whole, refresh.Kind);
        Assert.Equal(1, rig.Model.TrackIndex);
        Assert.Equal(45, RollKeyEdits.EditedNotes(rig.Model)[0].Pitch);
        Assert.True(rig.ModelIsCurrent());

        rig.Screen.ActiveTrack = 0;
        Assert.Equal(RollRefreshKind.Whole, rig.Sync.Refresh().Kind);
        Assert.Equal(0, rig.Model.TrackIndex);
    }

    [Fact]
    public void AnotherStaffOrVoice_ReadsTheTrackAgain()
    {
        using var rig = new Rig();

        rig.Sync.SetVoice(1);

        Assert.Equal(RollRefreshKind.Whole, rig.Sync.Refresh().Kind);
        Assert.Equal(1, rig.Model.EditedVoice);
        rig.Sync.SetVoice(1);
        Assert.Equal(RollRefreshKind.Unchanged, rig.Sync.Refresh().Kind);
    }

    [Fact]
    public void ATimeSignatureChange_MovesTheBars_SoTheWholeTrackIsReadAndTheTicksFollow()
    {
        using var rig = new Rig();
        Assert.Equal(2 * BarTicks, rig.Model.Time.BarStart(2));

        Assert.True(rig.Run(new TimeSignatureCommand(1, 5, 4)).Success);
        var refresh = rig.Sync.Refresh();

        Assert.Equal(RollRefreshKind.Whole, refresh.Kind);
        Assert.Equal(5 * Quarter, rig.Model.Time.BarEnd(1) - rig.Model.Time.BarStart(1));
        Assert.Equal(BarTicks + (5 * Quarter), rig.Model.Time.BarStart(2));
        Assert.True(rig.ModelIsCurrent());

        Assert.True(rig.Sync.Run(rig.Screen.Undo).Success);
        Assert.Equal(RollRefreshKind.Whole, rig.Sync.Refresh().Kind);
        Assert.Equal(2 * BarTicks, rig.Model.Time.BarStart(2));
    }

    [Fact]
    public void ATempoOrKeyChange_AsksForANewPaint_WithTheNotesUnchanged()
    {
        using var rig = new Rig();
        var notes = RollKeyEdits.EditedNotes(rig.Model);

        Assert.True(rig.Run(new TempoCommand(1, 90)).Success);
        Assert.True(rig.Sync.Refresh().NeedsPaint);
        Assert.Equal(notes, RollKeyEdits.EditedNotes(rig.Model));

        Assert.True(rig.Run(new KeySignatureCommand(2, new MusicalKey(7, 1), isMinor: false)).Success);
        Assert.True(rig.Sync.Refresh().NeedsPaint);
        Assert.Equal(notes, RollKeyEdits.EditedNotes(rig.Model));
        Assert.True(rig.ModelIsCurrent());
    }

    [Fact]
    public void BarsInsertedOrDeleted_ReadTheWholeTrack_AndTheBarCountFollows()
    {
        using var rig = new Rig();

        Assert.True(rig.Run(new InsertBarsCommand(1, 2)).Success);
        Assert.Equal(RollRefreshKind.Whole, rig.Sync.Refresh().Kind);
        Assert.Equal(6, rig.Model.Time.BarCount);
        Assert.Empty(rig.Model.NotesInBar(1));
        Assert.True(rig.ModelIsCurrent());

        Assert.True(rig.Run(new DeleteBarsCommand(1, 2)).Success);
        Assert.Equal(RollRefreshKind.Whole, rig.Sync.Refresh().Kind);
        Assert.Equal(4, rig.Model.Time.BarCount);
        Assert.True(rig.ModelIsCurrent());
    }

    [Fact]
    public void Repeats_AreNotWrittenOut_SoBarsAndTheirNumbersStayInWrittenOrder()
    {
        using var rig = new Rig("\\track \"A\" :4 0.6 0.6 0.6 0.6 | \\ro 2.6 2.6 2.6 2.6 | \\rc 2 3.6 3.6 3.6 3.6 | 5.6 5.6 5.6 5.6 |");

        Assert.Equal(4, rig.Model.Time.BarCount);
        Assert.Equal(4 * BarTicks, rig.Model.Time.SongEnd);
        Assert.Equal(16, rig.Model.NoteCount);
        Assert.Equal("4.1", rig.Model.Time.BarBeatText(3 * BarTicks));
        Assert.Equal(4, rig.Model.NotesInBar(1).Count);

        Assert.True(rig.Run(RepeatCommand.End(2, 3)).Success);
        rig.Sync.Refresh();

        Assert.Equal(4, rig.Model.Time.BarCount);
        Assert.Equal(16, rig.Model.NoteCount);
        Assert.True(rig.ModelIsCurrent());
    }

    [Fact]
    public void ASongReload_GetsANewModel_AndTheOldSyncStopsCounting()
    {
        var first = new Rig();
        first.Sync.Dispose();
        first.Run(Add(2 * BarTicks));
        Assert.Equal(RollRefreshKind.Unchanged, first.Sync.Refresh().Kind);

        using var reloaded = new Rig("\\track \"X\" :4 7.6 7.6 7.6 7.6 |");

        Assert.Equal(4, reloaded.Model.NoteCount);
        Assert.Equal(1, reloaded.Model.Time.BarCount);
        first.Screen.Dispose();
    }

    // ----- Cursor and places (FR-T01, T02, T04, T10, T11, T13, T14) -----

    [Fact]
    public void TheCursor_IsOneForBothViews_AndGivesTheRollsTick()
    {
        using var rig = new Rig();
        rig.Screen.Cursor.GoToBar(2);
        rig.Screen.Cursor.NextBeat();
        rig.Screen.Cursor.NextBeat();

        Assert.Equal((2 * BarTicks) + (2 * Quarter), rig.Sync.CursorTick());
    }

    [Fact]
    public void AClickOnANoteInTheRoll_PutsTheScoreCursorOnIt_AndThePanelsFollow()
    {
        using var rig = new Rig();
        rig.Screen.SetViewport(1100, 700, 1);
        rig.Screen.Draw().Dispose();
        var panel = new EditorSidePanel(rig.Screen, new EditorToolbar(rig.Screen));

        Assert.True(rig.Sync.PlaceCursorOn(Rig.ItemAt(1, 2)));

        Assert.Equal((1, 2, LowestString), (rig.Screen.Cursor.Bar, rig.Screen.Cursor.Beat, rig.Screen.Cursor.StringNumber));
        Assert.Equal("5", panel.Value(PanelField.Fret));
        Assert.Equal("6", panel.Value(PanelField.String));
        Assert.False(rig.Sync.PlaceCursorOn(Rig.ItemAt(1, 2, 3)));
    }

    [Fact]
    public void TheSongStripAndGoToBar_GiveTheTickTheRollScrollsTo_AndTheRollsScrollGivesTheBarBack()
    {
        using var rig = new Rig();
        Assert.True(EditorGoTo.Run(rig.Screen, "3").Success);

        Assert.Equal(2 * BarTicks, rig.Sync.TickOfBar(rig.Screen.Cursor.Bar));
        Assert.Equal(rig.Screen.Cursor.Bar, rig.Model.Time.BarAt(rig.Sync.TickOfBar(rig.Screen.Cursor.Bar)));
        Assert.Equal(0, rig.Sync.TickOfBar(-4));
        Assert.Equal(3 * BarTicks, rig.Sync.TickOfBar(99));
    }

    [Fact]
    public void TheRollsZoom_IsSeparateFromTheScoresZoom()
    {
        using var rig = new Rig();
        var view = new RollViewport { Width = 900, Height = 400 };
        double scoreZoom = rig.Screen.Zoom;

        view.ZoomTimeAt(100, 2);
        view.ZoomPitchAt(100, 2);

        Assert.Equal(scoreZoom, rig.Screen.Zoom);
    }

    // ----- The shared selection (BR-GA26, FR-T04, T05, T10, T11) -----

    [Fact]
    public void RollItems_OfTenThousandSelectedNotes_IsQuick_InOrder_AndKeptUntilTheSelectionChanges()
    {
        const int bars = 320;
        var bar = string.Join(" ", Enumerable.Repeat("(0.6 2.5)", 16));
        using var rig = new Rig("\\track \"A\" :16 " + string.Join(" | ", Enumerable.Repeat(bar, bars)) + " |");
        var notes = rig.Screen.Score.Tracks[0].Staves[0].Bars.SelectMany(one => one.Voices[0].Beats).SelectMany(beat => beat.Notes).ToList();
        rig.Screen.Selection.SelectNotes(notes);
        _ = rig.Model;

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var first = rig.Sync.RollItems();
        watch.Stop();

        Assert.Equal(rig.Screen.Selection.Items, first);
        Assert.True(watch.ElapsedMilliseconds < 200, $"{watch.ElapsedMilliseconds} ms");
        Assert.Same(first, rig.Sync.RollItems());
        rig.Screen.Selection.SelectNote(notes[0]);
        Assert.Single(rig.Sync.RollItems());
    }

    [Fact]
    public void ANoteSelectedInTheScore_IsTheSameNoteInTheRoll_AndBack()
    {
        using var rig = new Rig();
        rig.Screen.Selection.SelectNote(rig.NoteAt(1, 2));

        var inRoll = rig.Sync.RollItems();
        rig.Screen.Selection.Clear();
        rig.Sync.SelectFromRoll(inRoll, SelectionMode.New);

        Assert.Equal([Rig.ItemAt(1, 2)], inRoll);
        Assert.Equal([Rig.ItemAt(1, 2)], rig.Screen.Selection.Items);
    }

    [Fact]
    public void AChordSelectedAsAWholeBeat_IsEveryNoteOfTheChordInTheRoll_AndTheRollCanTakeOneOut()
    {
        using var rig = new Rig("\\track \"A\" :4 (0.6 2.5) r r r |");
        rig.Screen.Selection.SelectBeat(rig.BeatAt(0, 0));

        var inRoll = rig.Sync.RollItems();

        Assert.Equal([Rig.ItemAt(0, 0, 1), Rig.ItemAt(0, 0, 2)], inRoll.OrderBy(item => item.NoteKey));

        rig.Sync.SelectFromRoll([Rig.ItemAt(0, 0, 1)], SelectionMode.Subtract);

        Assert.Equal([Rig.ItemAt(0, 0, 2)], rig.Screen.Selection.Items);
        rig.Sync.SelectFromRoll([Rig.ItemAt(0, 0, 1)], SelectionMode.Add);
        Assert.Equal(2, rig.Sync.RollItems().Count);
    }

    [Fact]
    public void ATieChain_IsOneRollNoteNamedByAnyOfItsNotes_AndTheScoreGetsEveryNoteOfTheChain()
    {
        using var rig = new Rig("\\track \"A\" :4 r r 0.6 -.6 | -.6 r r r |");
        var first = Rig.ItemAt(0, 2);
        Assert.Single(rig.Model.NotesInBar(0));

        rig.Screen.Selection.SelectNote(rig.NoteAt(1, 0));
        Assert.Equal([first], rig.Sync.RollItems());

        rig.Screen.Selection.SelectBeat(rig.BeatAt(0, 3));
        Assert.Equal([first], rig.Sync.RollItems());

        rig.Sync.SelectFromRoll([first], SelectionMode.New);
        Assert.Equal([first, Rig.ItemAt(0, 3), Rig.ItemAt(1, 0)], rig.Screen.Selection.Items);
        Assert.Equal([first], rig.Sync.RollItems());

        rig.Sync.SelectFromRoll([first], SelectionMode.Subtract);
        Assert.True(rig.Screen.Selection.IsEmpty);
    }

    [Fact]
    public void ARollSelection_ReplacesAddsAndClears_LikeTheScoresSelection()
    {
        using var rig = new Rig();
        rig.Sync.SelectFromRoll([Rig.ItemAt(0, 0), Rig.ItemAt(0, 1)], SelectionMode.New);
        rig.Sync.SelectFromRoll([Rig.ItemAt(2, 0)], SelectionMode.Add);
        Assert.Equal(3, rig.Screen.Selection.Items.Count);

        rig.Sync.SelectFromRoll([Rig.ItemAt(0, 0)], SelectionMode.Subtract);
        Assert.Equal([Rig.ItemAt(0, 1), Rig.ItemAt(2, 0)], rig.Screen.Selection.Items);

        rig.Sync.SelectFromRoll([Rig.ItemAt(3, 3)], SelectionMode.New);
        Assert.Equal([Rig.ItemAt(3, 3)], rig.Screen.Selection.Items);

        rig.Sync.SelectFromRoll([], SelectionMode.New);
        Assert.True(rig.Screen.Selection.IsEmpty);
    }

    [Fact]
    public void NotesOfOtherTracks_AreNotInTheRollsSelection()
    {
        using var rig = new Rig();
        rig.Screen.Selection.SelectNote(rig.NoteAt(0, 0, 2, track: 1));

        Assert.Empty(rig.Sync.RollItems());
    }

    [Fact]
    public void ASelectedNoteOfAnotherVoice_IsNotOneOfTheRollsOwnSelectedNotes()
    {
        using var rig = new Rig("\\track \"A\" :4 0.6 r r r | r.1 | \\voice :4 r 2.6 r r | r.1 |");
        rig.Sync.FollowsActiveVoice = true;
        rig.Screen.Selection.SelectNote(rig.NoteAt(0, 0));
        Assert.Single(rig.Sync.OwnRollItems());

        rig.Screen.Cursor.SetVoice(2);

        Assert.Single(rig.Sync.RollItems());
        Assert.Empty(rig.Sync.OwnRollItems());
    }

    [Fact]
    public void BarsSelectedInTheScore_ShowSelectedInTheRoll()
    {
        using var rig = new Rig();
        rig.Screen.Selection.SelectBars(rig.Score, 0, 0, 1, 2);

        Assert.Equal([1, 2], rig.Sync.SelectedBars().Order());

        rig.Screen.Selection.Toggle(rig.BeatAt(1, 0));
        Assert.Equal([2], rig.Sync.SelectedBars());
    }

    [Fact]
    public void TheRollsSelection_IsKeptByARollEdit_ThatFollowsTheNotesItMade()
    {
        using var rig = new Rig();
        var edit = new RollChangeCommand(0, 0, 0, [], [new RollNoteChange(2 * BarTicks, Quarter, Quarter, MiddleE)], "Add note", 240);

        Assert.True(rig.Run(edit).Success);
        rig.Sync.SelectFromRoll(edit.Placed, SelectionMode.New);

        Assert.Single(rig.Screen.Selection.Items);
        Assert.Single(rig.Sync.RollItems());
        Assert.Equal(MiddleE, rig.Model.Find(rig.Sync.RollItems()[0])!.Pitch);
    }

    // ----- Bars inserted or deleted: the selection stays on its notes (SS-PR-S1-22) -----

    [Fact]
    public void InsertingABarBeforeTheSelection_KeepsTheSelectionOnTheSameNotes_AndUndoBringsItBack()
    {
        using var rig = new Rig();
        var chosen = rig.NoteAt(2, 1);
        rig.Screen.Selection.SelectNote(chosen);

        Assert.True(rig.Run(new InsertBarsCommand(1, 2)).Success);

        var item = Assert.Single(rig.Screen.Selection.Items);
        Assert.Equal(4, item.Position.Bar);
        Assert.Same(chosen, rig.NoteOfItem(item));
        Assert.Equal(item, Assert.Single(rig.Sync.RollItems()));

        Assert.True(rig.Sync.Run(rig.Screen.Undo).Success);
        var back = Assert.Single(rig.Screen.Selection.Items);
        Assert.Equal(2, back.Position.Bar);
        Assert.Same(chosen, rig.NoteOfItem(back));

        Assert.True(rig.Sync.Run(rig.Screen.Redo).Success);
        Assert.Equal(4, Assert.Single(rig.Screen.Selection.Items).Position.Bar);
    }

    [Fact]
    public void DeletingABarBeforeTheSelection_KeepsTheSelectionOnTheSameNotes_AndAWholeBeatToo()
    {
        using var rig = new Rig();
        var chosen = rig.NoteAt(3, 0);
        rig.Screen.Selection.SelectNote(chosen);
        rig.Screen.Selection.Toggle(rig.BeatAt(2, 3));

        Assert.True(rig.Run(new DeleteBarsCommand(0, 1)).Success);

        Assert.Equal([new BeatPosition(0, 0, 0, 0, 3), new BeatPosition(0, 0, 1, 0, 0)], rig.Screen.Selection.Items.Select(item => item.Position).OrderBy(position => position.Bar));
        Assert.Contains(rig.Screen.Selection.Items, item => item.IsWholeBeat && item.Position.Bar == 0);
        Assert.Same(chosen, rig.NoteOfItem(rig.Screen.Selection.Items.Single(item => !item.IsWholeBeat)));
    }

    [Fact]
    public void DeletingTheBarOfTheSelection_ClearsItsItems_ButKeepsTheOnesInOtherBars()
    {
        using var rig = new Rig();
        rig.Screen.Selection.SelectNote(rig.NoteAt(1, 1));
        rig.Screen.Selection.Toggle(rig.BeatAt(3, 0), rig.NoteAt(3, 0));

        Assert.True(rig.Run(new DeleteBarsCommand(1, 1)).Success);

        var item = Assert.Single(rig.Screen.Selection.Items);
        Assert.Equal(2, item.Position.Bar);

        Assert.True(rig.Sync.Run(rig.Screen.Undo).Success);
        Assert.Equal(3, Assert.Single(rig.Screen.Selection.Items).Position.Bar);
    }

    [Fact]
    public void ARollEditThatLeavesTheBarCount_DoesNotMoveTheSelection()
    {
        using var rig = new Rig();
        rig.Screen.Selection.SelectNote(rig.NoteAt(1, 1));

        Assert.True(rig.Run(Add(2 * BarTicks)).Success);

        Assert.Equal([Rig.ItemAt(1, 1)], rig.Screen.Selection.Items);
        Assert.Null(rig.Sync.LastBarChange);
    }

    // ----- The roll's time selection after bars come or go -----

    private static RollTimeRange? After(Rig rig, IEditCommand command, RollTimeRange range)
    {
        Assert.True(rig.Run(command).Success);
        return RollSync.KeepTimeRange(range, rig.Sync.LastBarChange!);
    }

    [Fact]
    public void BarsInsertedBeforeTheTimeSelection_PushItLater_ItStaysOnTheSameMusic()
    {
        using var rig = new Rig();

        var kept = After(rig, new InsertBarsCommand(1, 1), new RollTimeRange(BarTicks + Quarter, BarTicks + (2 * Quarter)));

        Assert.Equal(new RollTimeRange((2 * BarTicks) + Quarter, (2 * BarTicks) + (2 * Quarter)), kept);
    }

    [Fact]
    public void BarsInsertedInsideTheTimeSelection_MakeItLonger_AndBarsAfterItLeaveItAlone()
    {
        using var rig = new Rig();
        var crossing = new RollTimeRange(3000, BarTicks + Quarter);

        var longer = After(rig, new InsertBarsCommand(1, 1), crossing);
        var alone = After(rig, new InsertBarsCommand(5, 1), crossing);

        Assert.Equal(new RollTimeRange(3000, (2 * BarTicks) + Quarter), longer);
        Assert.Equal(crossing, alone);
    }

    [Fact]
    public void ABarInsertedRightWhereTheTimeSelectionEnds_IsNotPartOfIt()
    {
        using var rig = new Rig();

        var kept = After(rig, new InsertBarsCommand(1, 1), new RollTimeRange(0, BarTicks));

        Assert.Equal(new RollTimeRange(0, BarTicks), kept);
    }

    [Fact]
    public void BarsDeletedBeforeTheTimeSelection_PullItEarlier()
    {
        using var rig = new Rig();

        var kept = After(rig, new DeleteBarsCommand(0, 0), new RollTimeRange(BarTicks + Quarter, BarTicks + (2 * Quarter)));

        Assert.Equal(new RollTimeRange(Quarter, 2 * Quarter), kept);
    }

    [Fact]
    public void BarsDeletedInsideTheTimeSelection_CutItShort_AndDeletingAllOfItClearsIt()
    {
        using var rig = new Rig();
        var kept = After(rig, new DeleteBarsCommand(1, 1), new RollTimeRange(3000, BarTicks + Quarter + 100));
        Assert.Equal(new RollTimeRange(3000, BarTicks), kept);

        using var other = new Rig();
        Assert.Null(After(other, new DeleteBarsCommand(1, 1), new RollTimeRange(BarTicks + Quarter, BarTicks + (2 * Quarter))));
        Assert.Null(RollSync.KeepTimeRange(null, rig.Sync.LastBarChange!));
    }

    [Fact]
    public void UndoOfABarInsert_PutsTheTimeSelectionBack()
    {
        using var rig = new Rig();
        var range = new RollTimeRange(BarTicks + Quarter, BarTicks + (2 * Quarter));
        var pushed = After(rig, new InsertBarsCommand(1, 1), range);
        Assert.True(rig.Sync.Run(rig.Screen.Undo).Success);

        var back = RollSync.KeepTimeRange(pushed, rig.Sync.LastBarChange!);

        Assert.Equal(range, back);
    }

    // ----- Audio add-on notes and MIDI songs (FR-L09, T20) -----

    [Fact]
    public void UnsureNotesFromAudio_AreMarkedInTheRollAsInTheScore()
    {
        var unsure = new NoteMark(0, 1, 0, 45, LowestString, Sure: false, HeardAsPitch: 46, AfterBend: false);
        using var rig = new Rig(TwoTracks, new AudioCheck(Checked: false, [unsure]));

        Assert.Equal([Rig.ItemAt(1, 0)], rig.Sync.UnsureItems());
        using var plain = new Rig();
        Assert.Empty(plain.Sync.UnsureItems());
    }

    [Fact]
    public void AMidiSong_ShowsItsNotesInTheRollWithTheExactTiming()
    {
        using var saved = new RollSaveRig(":4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        saved.SetValues(1, new NotePerformance(Velocity: 90, OffsetTicks: 60, LengthTicks: 700));
        Assert.Equal("", saved.Save("song.mid", out _));

        var screen = new EditorScreen(saved.Open("song.mid"));
        using var sync = new RollSync(screen);

        var note = RollKeyEdits.EditedNotes(sync.Model!)[1];
        Assert.Equal((Quarter + 60, Quarter, 700, 90, 42), (note.Start, note.WrittenStart, note.SoundTicks, note.Velocity, note.Pitch));
        screen.Dispose();
    }

    [Fact]
    public void AWholeSongSelected_AndOneInsertedBar_KeepsTheSameBeats_InLittleTime()
    {
        const int Bars = 2500;
        const double MostSeconds = 4;
        string bar = ":16 " + string.Join(" ", Enumerable.Repeat("0.6", 16)) + " |";
        using var rig = new Rig("\\track \"A\" " + string.Join(" ", Enumerable.Repeat(bar, Bars)));
        rig.Screen.Selection.SelectSong(rig.Score);
        var expected = rig.Screen.Selection.Items.Select(item => item with { Position = item.Position with { Bar = item.Position.Bar + 1 } }).ToList();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        Assert.True(rig.Run(new InsertBarsCommand(0, 1)).Success);

        Assert.InRange(watch.Elapsed.TotalSeconds, 0, MostSeconds);
        Assert.Equal(40000, expected.Count);
        Assert.Equal(expected, rig.Screen.Selection.Items);
    }

    [Fact]
    public void TheCursorAfterASeptuplet_IsOnTheWrittenStartOfTheNoteThere()
    {
        string group = string.Join(" ", Enumerable.Repeat("3.6{tu 7}", 7));
        using var rig = new Rig($"\\track \"A\" :16 {group} :4 5.6 r r |");
        rig.Screen.Cursor.GoToBar(0);
        for (int beat = 0; beat < 7; beat++)
        {
            rig.Screen.Cursor.NextBeat();
        }

        long tick = rig.Sync.CursorTick();

        Assert.Equal(Quarter, tick);
        var context = new RollKeyContext(0, 0, 0, false, 240, false);
        Assert.Equal("There is already a note here.", RollKeyEdits.Insert(rig.Model, context, tick, 45, 240).Message);
    }

    [Fact]
    public void ARightClickInsideASelectionOfThree_KeepsAllThree_AndPutsTheCursorOnTheClickedNote()
    {
        using var rig = new Rig();
        SelectedItem[] three = [Rig.ItemAt(0, 0), Rig.ItemAt(0, 1), Rig.ItemAt(1, 2)];
        rig.Screen.Selection.Combine(rig.Screen.Score, three, SelectionCombine.Add);

        Assert.True(rig.Sync.PlaceCursorOn(Rig.ItemAt(1, 2)));

        Assert.Equal((1, 2), (rig.Screen.Cursor.Bar, rig.Screen.Cursor.Beat));
        Assert.Equal(3, rig.Screen.Selection.Items.Count);
    }
    // ----- The loop and the time selection when bars change their length (SS-QB11-C11-C01) -----

    // A bar of 2/4 between bars of 4/4: the bars start at 0, 3840, 5760, 9600 and 13440.
    private const string ShortSecondBar =
        "\\track \"A\" :4 1.6 r r r | \\ts 2 4 r r | \\ts 4 4 r r r r | r r r r | r r r r |";

    private const string FiveEmptyBars = "\\track \"A\" :4 r r r r | r r r r | r r r r | r r r r | r r r r |";

    private static Rig LoopRig(string song, bool hasRoll, RollTimeRange loop)
    {
        var rig = new Rig(song);
        if (hasRoll)
        {
            rig.Screen.RollSync = rig.Sync;
        }

        rig.Screen.SetLoop(loop);
        return rig;
    }

    private static void AssertLoopAfter(Rig rig, IEditCommand command, RollTimeRange expected)
    {
        var before = rig.Screen.Loop;

        var result = rig.Screen.Apply(command);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, rig.Screen.Loop);
        Assert.True(rig.Screen.Undo().Success);
        Assert.Equal(before, rig.Screen.Loop);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABarThatGetsLonger_PushesTheLoopBehindIt_AndUndoBringsItBack(bool hasRoll)
    {
        using var rig = LoopRig(ShortSecondBar, hasRoll, new RollTimeRange(5760, 13440));

        AssertLoopAfter(rig, new TimeSignatureCommand(1, 4, 4), new RollTimeRange(7680, 15360));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABarBehindTheLoopThatGetsLonger_DoesNotMoveIt(bool hasRoll)
    {
        using var rig = LoopRig(ShortSecondBar, hasRoll, new RollTimeRange(0, 3840));

        AssertLoopAfter(rig, new TimeSignatureCommand(1, 4, 4), new RollTimeRange(0, 3840));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APickupSetAndRemoved_KeepsTheLoopOnItsBars(bool hasRoll)
    {
        using var rig = LoopRig(ShortSecondBar, hasRoll, new RollTimeRange(5760, 13440));

        AssertLoopAfter(rig, new PickupBarCommand(4), new RollTimeRange(2880, 10560));
        Assert.True(rig.Screen.Apply(new PickupBarCommand(4)).Success);
        AssertLoopAfter(rig, new PickupBarCommand(0), new RollTimeRange(5760, 13440));
    }

    [Theory]
    [InlineData(false, 7680, 11520)]
    [InlineData(true, 7680, 11520)]
    [InlineData(false, 7680, 15360)]
    [InlineData(true, 7680, 15360)]
    [InlineData(false, 15360, 19200)]
    [InlineData(true, 15360, 19200)]
    public void JoinedBars_LeaveTheLoopWhereItIs(bool hasRoll, int start, int end)
    {
        using var rig = LoopRig(FiveEmptyBars, hasRoll, new RollTimeRange(start, end));

        AssertLoopAfter(rig, new JoinBarsCommand(1, 2), new RollTimeRange(start, end));
    }

    [Fact]
    public void BarsInsertedWithoutARoll_PushTheLoopLater()
    {
        using var rig = LoopRig(FiveEmptyBars, hasRoll: false, new RollTimeRange(7680, 11520));

        AssertLoopAfter(rig, new InsertBarsCommand(0, 1), new RollTimeRange(11520, 15360));
    }

    [Fact]
    public void TheTimeSelection_FollowsABarThatGetsLonger()
    {
        using var rig = new Rig(ShortSecondBar);

        var kept = After(rig, new TimeSignatureCommand(1, 4, 4), new RollTimeRange(5760 + Quarter, 9600));

        Assert.Equal(new RollTimeRange(7680 + Quarter, 11520), kept);
    }

}
