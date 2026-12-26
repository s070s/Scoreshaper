using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollKeyEditTests
{
    private const int Quarter = 960;
    private const int Eighth = 480;
    private const int FretThreeOnA = 48;
    private const int FretFiveOnD = 55;
    private const int Semitone = 1;
    private const int Octave = 12;
    private const int Forward = 1;
    private const int Back = -1;

    private const string Header = "\\title \"T\" . ";
    private const string ThreeNotes = Header + ":4 3.5 5.4 3.5 r | r r r r | r r r r | r r r r |";
    private const string OneNote = Header + ":4 r 3.5 r r | r r r r | r r r r | r r r r |";
    private const string NoteAtStart = Header + ":4 3.5 r r r | r r r r | r r r r | r r r r |";
    private const string NoteAtEnd = Header + ":4 r r r r | r r r r | r r r r | r r r 3.5 |";
    private const string HighNote = Header + ":4 24.3 r r r | r r r r | r r r r | r r r r |";
    private const string Empty = Header + ":4 r r r r | r r r r | r r r r | r r r r |";
    private const string FaintSecondVoice =
        Header + "\\track \"A\" :4 r r r r | r r r r | r r r r | r r r r | \\voice :4 r r r 0.3 | r r r r | r r r r | r r r r |";
    private const string Drums = Header + "\\track \"Drums\" \\instrument percussion :4 36 38 42 49 | r r r r | r r r r | r r r r |";

    private sealed class Rig
    {
        public Rig(string alphaTex, bool isDrumStaff = false)
        {
            Screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
            Context = new RollKeyContext(0, 0, 0, isDrumStaff, Eighth, false);
            Model = RollModel.Build(Screen.Score, 0, 0);
        }

        public EditorScreen Screen { get; }

        public RollModel Model { get; private set; }

        public RollKeyContext Context { get; }

        public SelectedItem ItemAt(long start, int pitch) =>
            Model.NotesIn(start, start + 1, pitch, pitch).Single(note => note.Start == start && !note.IsFaint).Item;

        /// <summary>Applies the edit's command the way the Editor does (one undo step) and reads the model again.</summary>
        public void Apply(RollKeyEdit edit)
        {
            var command = Assert.IsType<RollChangeCommand>(edit.Command);
            var result = Screen.Apply(command);
            Assert.True(result.Success, result.Message);
            Model = RollModel.Build(Screen.Score, 0, 0);
        }

        public string Notes() => string.Join(" ", RollKeyEdits.EditedNotes(Model).Select(note => $"{note.Start}+{note.SoundTicks}:{note.Pitch}"));
    }

    [Fact]
    public void SemitoneUp_MovesTheNote_KeepsItsString_AndIsOneUndoStep()
    {
        var rig = new Rig(OneNote);
        var item = rig.ItemAt(Quarter, FretThreeOnA);
        var original = rig.Model.Find(item)!;
        var before = EditTestHelper.SavedContent(rig.Screen.Score);

        rig.Apply(RollKeyEdits.MoveInPitch(rig.Model, [item], rig.Context, Semitone));

        var moved = Assert.Single(RollKeyEdits.EditedNotes(rig.Model));
        Assert.Equal((Quarter, FretThreeOnA + 1), (moved.Start, moved.Pitch));
        Assert.Equal((original.StringNumber, 4), (moved.StringNumber, moved.Fret));
        Assert.Equal(1, rig.Screen.History.UndoSteps);
        rig.Screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
    }

    [Fact]
    public void SemitoneUp_OnTheLastFret_LeavesTheStringAndTheFretChoicePicksAnother()
    {
        var rig = new Rig(HighNote);
        var original = Assert.Single(RollKeyEdits.EditedNotes(rig.Model));
        int pitch = original.Pitch;
        var item = original.Item;

        rig.Apply(RollKeyEdits.MoveInPitch(rig.Model, [item], rig.Context, Semitone));

        var moved = Assert.Single(RollKeyEdits.EditedNotes(rig.Model));
        Assert.Equal(pitch + 1, moved.Pitch);
        Assert.NotEqual(original.StringNumber, moved.StringNumber);
        Assert.InRange(moved.Fret!.Value, 0, 24);
    }

    [Fact]
    public void OctaveUpAndDown_MoveTwelveSemitones()
    {
        var rig = new Rig(OneNote);
        var item = rig.ItemAt(Quarter, FretThreeOnA);

        rig.Apply(RollKeyEdits.MoveInPitch(rig.Model, [item], rig.Context, Octave));
        Assert.Equal($"{Quarter}+{Quarter}:{FretThreeOnA + Octave}", rig.Notes());

        rig.Apply(RollKeyEdits.MoveInPitch(rig.Model, [rig.ItemAt(Quarter, FretThreeOnA + Octave)], rig.Context, -Octave));
        Assert.Equal($"{Quarter}+{Quarter}:{FretThreeOnA}", rig.Notes());
        Assert.Equal(2, rig.Screen.History.UndoSteps);
    }

    [Fact]
    public void HoldingAnArrow_RepeatsTheMove_OneUndoStepForEachPress()
    {
        var rig = new Rig(OneNote);

        for (int press = 1; press <= 3; press++)
        {
            rig.Apply(RollKeyEdits.MoveInPitch(rig.Model, [rig.ItemAt(Quarter, FretThreeOnA + press - 1)], rig.Context, Semitone));
        }

        Assert.Equal($"{Quarter}+{Quarter}:{FretThreeOnA + 3}", rig.Notes());
        Assert.Equal(3, rig.Screen.History.UndoSteps);
    }

    [Fact]
    public void RightAndLeft_MoveByOneGridStep_AndShiftByOneBeat()
    {
        var rig = new Rig(OneNote);

        rig.Apply(RollKeyEdits.MoveInTime(rig.Model, [rig.ItemAt(Quarter, FretThreeOnA)], rig.Context, Forward, byBeat: false));
        Assert.Equal($"{Quarter + Eighth}+{Quarter}:{FretThreeOnA}", rig.Notes());

        rig.Apply(RollKeyEdits.MoveInTime(rig.Model, [rig.ItemAt(Quarter + Eighth, FretThreeOnA)], rig.Context, Forward, byBeat: true));
        Assert.Equal($"{(2 * Quarter) + Eighth}+{Quarter}:{FretThreeOnA}", rig.Notes());

        rig.Apply(RollKeyEdits.MoveInTime(rig.Model, [rig.ItemAt((2 * Quarter) + Eighth, FretThreeOnA)], rig.Context, Back, byBeat: false));
        Assert.Equal($"{2 * Quarter}+{Quarter}:{FretThreeOnA}", rig.Notes());
        Assert.Equal(3, rig.Screen.History.UndoSteps);
    }

    [Fact]
    public void SeveralSelectedNotes_MoveTogether_NoteByNote_InOneUndoStep()
    {
        var rig = new Rig(ThreeNotes);
        var selection = new[] { rig.ItemAt(0, FretThreeOnA), rig.ItemAt(Quarter, FretFiveOnD) };
        Assert.Equal($"0+{Quarter}:48 {Quarter}+{Quarter}:55 {2 * Quarter}+{Quarter}:48", rig.Notes());

        rig.Apply(RollKeyEdits.MoveInPitch(rig.Model, selection, rig.Context, Semitone));

        Assert.Equal($"0+{Quarter}:49 {Quarter}+{Quarter}:56 {2 * Quarter}+{Quarter}:48", rig.Notes());
        Assert.Equal(1, rig.Screen.History.UndoSteps);
    }

    [Fact]
    public void MovingEarlierThanTheSong_IsRefusedAndSaysWhy()
    {
        var rig = new Rig(NoteAtStart);

        var edit = RollKeyEdits.MoveInTime(rig.Model, [rig.ItemAt(0, FretThreeOnA)], rig.Context, Back, byBeat: false);

        Assert.Null(edit.Command);
        Assert.Equal("The notes are already at the start of the song.", edit.Message);
    }

    [Fact]
    public void MovingLaterThanTheSong_IsRefusedAndSaysWhy()
    {
        var rig = new Rig(NoteAtEnd);
        long start = (15 * Quarter);

        var edit = RollKeyEdits.MoveInTime(rig.Model, [rig.ItemAt(start, FretThreeOnA)], rig.Context, Forward, byBeat: true);

        Assert.Null(edit.Command);
        Assert.Equal("The notes are already at the end of the song.", edit.Message);
    }

    [Fact]
    public void MovingBackTwice_ReachesTheStart()
    {
        var rig = new Rig(OneNote);

        rig.Apply(RollKeyEdits.MoveInTime(rig.Model, [rig.ItemAt(Quarter, FretThreeOnA)], rig.Context, Back, byBeat: false));
        rig.Apply(RollKeyEdits.MoveInTime(rig.Model, [rig.ItemAt(Quarter - Eighth, FretThreeOnA)], rig.Context, Back, byBeat: false));

        Assert.Equal($"0+{Quarter}:{FretThreeOnA}", rig.Notes());
    }

    [Fact]
    public void DrumNotes_AreNotMovedByKeys_WhenTheViewHasNoDrumRows()
    {
        var rig = new Rig(Drums, isDrumStaff: true);
        var hit = RollKeyEdits.EditedNotes(rig.Model)[0];

        var edit = RollKeyEdits.MoveInPitch(rig.Model, [hit.Item], rig.Context, Semitone);

        Assert.Null(edit.Command);
        Assert.Equal("This drum track has no rows in the piano roll yet.", edit.Message);
    }

    [Fact]
    public void NothingSelected_MovesAndDeletesNothing()
    {
        var rig = new Rig(OneNote);

        Assert.Same(RollKeyEdit.Nothing, RollKeyEdits.MoveInPitch(rig.Model, [], rig.Context, Semitone));
        Assert.Same(RollKeyEdit.Nothing, RollKeyEdits.MoveInTime(rig.Model, [], rig.Context, Forward, byBeat: false));
        Assert.Same(RollKeyEdit.Nothing, RollKeyEdits.Delete(rig.Model, [], rig.Context));
    }

    [Fact]
    public void Delete_ForACut_IsNamedCutInTheUndoText()
    {
        var rig = new Rig(ThreeNotes);

        var edit = RollKeyEdits.Delete(rig.Model, [rig.ItemAt(0, FretThreeOnA)], rig.Context, "Cut");

        Assert.Equal("Cut", edit.Command!.Description);
        Assert.Contains("RollKeyEdits.Delete(Model, SelectedNotes(), KeyContext(), \"Cut\")", AppSource.File("ViewModels", "PianoRollViewModel.Clipboard.cs"));
    }

    [Fact]
    public void Delete_RemovesTheSelectedNotes_InOneUndoStep()
    {
        var rig = new Rig(ThreeNotes);

        rig.Apply(RollKeyEdits.Delete(rig.Model, [rig.ItemAt(0, FretThreeOnA), rig.ItemAt(Quarter, FretFiveOnD)], rig.Context));

        Assert.Equal($"{2 * Quarter}+{Quarter}:48", rig.Notes());
        Assert.Equal(1, rig.Screen.History.UndoSteps);
    }

    [Fact]
    public void Delete_LeavesTheNotesOfOtherVoices()
    {
        var rig = new Rig(FaintSecondVoice);
        var faint = rig.Model.NotesInBar(0).Single(note => note.IsFaint);

        var edit = RollKeyEdits.Delete(rig.Model, [faint.Item], rig.Context);

        Assert.Null(edit.Command);
    }

    [Fact]
    public void Insert_AddsANoteOfTheGivenLengthAtTheCursorsTickAndPitch()
    {
        var rig = new Rig(Empty);

        rig.Apply(RollKeyEdits.Insert(rig.Model, rig.Context, Quarter, 60, Eighth));

        Assert.Equal($"{Quarter}+{Eighth}:60", rig.Notes());
        Assert.Equal(1, rig.Screen.History.UndoSteps);
    }

    [Fact]
    public void Insert_OnANoteThatIsThere_IsRefused()
    {
        var rig = new Rig(OneNote);

        var edit = RollKeyEdits.Insert(rig.Model, rig.Context, Quarter, FretThreeOnA, Quarter);

        Assert.Null(edit.Command);
        Assert.Equal("There is already a note here.", edit.Message);
    }

    [Fact]
    public void Insert_OnADrumStaffWithoutDrumRows_IsRefused()
    {
        var rig = new Rig(Drums, isDrumStaff: true);

        Assert.Equal("This drum track has no rows in the piano roll yet.", RollKeyEdits.Insert(rig.Model, rig.Context, Quarter, 38, Quarter).Message);
    }

    [Fact]
    public void SelectAll_GivesEveryNoteOfTheEditedVoiceOnly()
    {
        var rig = new Rig(ThreeNotes);
        var withFaint = new Rig(FaintSecondVoice);

        Assert.Equal(3, RollKeyEdits.SelectAll(rig.Model).Count);
        Assert.Empty(RollKeyEdits.SelectAll(withFaint.Model));
    }

    [Fact]
    public void MovedNotes_ComeBackAsPlacedNotes_SoTheSelectionFollowsThem()
    {
        var rig = new Rig(OneNote);
        var edit = RollKeyEdits.MoveInPitch(rig.Model, [rig.ItemAt(Quarter, FretThreeOnA)], rig.Context, Semitone);

        rig.Apply(edit);

        var placed = Assert.Single(((RollChangeCommand)edit.Command!).Placed);
        Assert.Equal(rig.ItemAt(Quarter, FretThreeOnA + 1), placed);
        Assert.Equal(new RollArea(Quarter, 2 * Quarter, FretThreeOnA + 1, FretThreeOnA + 1), edit.Area);
        Assert.Equal(FretThreeOnA + 1, edit.PitchToHear);
    }

    // ----- The view follows -----

    private static RollViewport View()
    {
        var view = new RollViewport { Width = 900, Height = 400, BeatWidth = 96, RowHeight = 14 };
        view.SetSong(RollModel.Build(TestSongs.FromAlphaTex(Empty), 0, 0).Time);
        view.TopPitch = 70;
        return view;
    }

    [Fact]
    public void Reveal_ScrollsSidewaysToANoteBeyondTheEdge_AndLeavesAVisibleNoteAlone()
    {
        var view = View();
        long scrollBefore = view.ScrollTick;

        RollFollow.Reveal(view, new RollArea(Quarter, 2 * Quarter, 60, 60));
        Assert.Equal(scrollBefore, view.ScrollTick);

        RollFollow.Reveal(view, new RollArea(14 * Quarter, 15 * Quarter, 60, 60));
        Assert.InRange(14 * Quarter, view.VisibleTicks.From, view.VisibleTicks.To);
        Assert.InRange(15 * Quarter, view.VisibleTicks.From, view.VisibleTicks.To);
    }

    [Fact]
    public void Reveal_ScrollsUpAndDownToAPitchOutOfView()
    {
        var view = View();

        RollFollow.Reveal(view, new RollArea(Quarter, 2 * Quarter, 100, 100));
        Assert.InRange(100, view.VisiblePitches.Low, view.VisiblePitches.High);

        RollFollow.Reveal(view, new RollArea(Quarter, 2 * Quarter, 20, 20));
        Assert.InRange(20, view.VisiblePitches.Low, view.VisiblePitches.High);
    }

    [Fact]
    public void MovingTheEndNoteOfASlurRight_LeavesNoSlurToARest_AndUndoGivesTheSlurBack()
    {
        var rig = new Rig(Header + ":4 3.5 5.4 5.3 r | r r r r |");
        var slur = new SlurCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null), new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), null)], false);
        Assert.True(rig.Screen.Apply(slur).Success);
        var before = EditTestHelper.SavedContent(rig.Screen.Score);

        rig.Apply(RollKeyEdits.MoveInTime(rig.Model, [rig.ItemAt(Quarter, FretFiveOnD)], rig.Context, Forward, byBeat: false));

        var beats = rig.Screen.Score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).ToList();
        Assert.All(beats.Where(beat => beat.IsLegatoOrigin), beat => Assert.NotEmpty(beat.NextBeat!.Notes));
        Assert.True(rig.Screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
    }

    // ----- Insert on a tab writes the open string -----

    private const string Bass = Header + "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 r 5.2 r r | r r r r |";

    private static Rig OnString(string alphaTex, int stringNumber, int beat)
    {
        var rig = new Rig(alphaTex);
        var target = rig.Screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat];
        rig.Screen.Cursor.MoveTo(target, StaffKind.Tab, stringNumber, null);
        return rig;
    }

    private static RollKeyEdit InsertAtCursor(Rig rig, long tick) =>
        RollKeyEdits.InsertAtCursor(rig.Model, rig.Context, tick, rig.Screen.Cursor, Quarter);

    [Theory]
    [InlineData("", 28)]
    [InlineData("\\capo 2 ", 30)]
    public void Insert_OnATabWritesTheOpenNoteOfTheCursorsString(string capo, int pitch)
    {
        // The lowest string is the cursor's string 1 here: the fourth string of the bass.
        var rig = OnString(Bass.Replace(":4 ", capo + ":4 ", StringComparison.Ordinal), 1, 0);

        rig.Apply(InsertAtCursor(rig, 0));

        var note = RollKeyEdits.EditedNotes(rig.Model)[0];
        Assert.Equal((0L, pitch, 1, 0), (note.Start, note.Pitch, note.StringNumber!.Value, note.Fret!.Value));
    }

    [Fact]
    public void Insert_OnAStringThatHasANoteOnTheBeatIsRefused()
    {
        var rig = OnString(Bass, 3, 1);

        var edit = InsertAtCursor(rig, Quarter);

        Assert.Null(edit.Command);
        Assert.Equal("There is already a note here.", edit.Message);
    }

    [Fact]
    public void Insert_OnATabDoesNotUseThePitchClickedElsewhere()
    {
        var rig = OnString(Bass, 3, 1);
        rig.Screen.Cursor.MoveTo(rig.Screen.Cursor.CurrentBeat!, StaffKind.Tab, 3, 60);
        rig.Screen.Cursor.MoveTo(rig.Screen.Cursor.CurrentBeat!, StaffKind.Tab, 2, null);

        rig.Apply(InsertAtCursor(rig, Quarter));

        Assert.Contains(RollKeyEdits.EditedNotes(rig.Model), note => note is { Pitch: 33, StringNumber: 2 });
    }

    [Fact]
    public void Insert_OnTheStaffOrADrumTrackUsesTheCursorsPitch()
    {
        var staff = new Rig(Empty);
        staff.Screen.Cursor.MoveTo(staff.Screen.Cursor.CurrentBeat!, StaffKind.Standard, null, 62);
        var drums = new Rig(Drums, isDrumStaff: true);

        var onStaff = InsertAtCursor(staff, Quarter);
        var onDrums = RollKeyEdits.InsertAtCursor(drums.Model, drums.Context, Quarter, drums.Screen.Cursor, Quarter);

        Assert.Equal(62, Assert.IsType<RollChangeCommand>(onStaff.Command).Additions[0].Pitch);
        Assert.Null(Assert.IsType<RollChangeCommand>(Assert.IsType<RollChangeCommand>(onStaff.Command)).Additions[0].StringNumber);
        Assert.Equal("This drum track has no rows in the piano roll yet.", onDrums.Message);
    }

    [Fact]
    public void RevealTicks_AtTheWidestBeat_LeavesRoomOnBothSides_AndASecondCallMovesNothing()
    {
        var view = View();
        view.BeatWidth = 100000;

        RollFollow.RevealTicks(view, 4 * Quarter, 4 * Quarter);

        var (from, to) = view.VisibleTicks;
        Assert.InRange(4 * Quarter, from + 1, to - 1);
        long scrolled = view.ScrollTick;
        RollFollow.RevealTicks(view, 4 * Quarter, 4 * Quarter);
        Assert.Equal(scrolled, view.ScrollTick);
    }
}
