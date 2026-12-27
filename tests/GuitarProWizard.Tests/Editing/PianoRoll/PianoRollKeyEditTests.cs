using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Audio;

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

    // ----- Notes moved press after press are worked out from where the first press found them (R16-T06-001) -----

    private const string Chord = Header + ":4 (3.5 5.4) 5.3 r r | r r r r |";
    private const string HalfAndQuarter = Header + "3.5.2 5.4.4 r.4 | r.1 |";
    private const string LastBeatAndNextBar = Header + ":4 r r r 3.5 | 5.4 r r r | r r r r |";
    private const string HighOnTheLowString = Header + ":4 22.6 r r r | r r r r |";
    private const string FourthBeat = Header + ":4 r 3.5 r 5.4 | r r r r |";
    private const string SameString = Header + ":4 r 3.5 5.5 r | r r r r |";
    private const string Neighbours = Header + ":4 3.5 5.4 r r | r r r r |";
    private const string SlurredThree = Header + ":4 3.5 5.4 5.3 r | r r r r |";

    /// <summary>A song with a run of arrow presses, pressed the way the roll does it: the notes a press placed stay selected.</summary>
    private sealed class RunRig
    {
        private readonly RollMoveRun run;

        public RunRig(EditorScreen screen, bool isDrumStaff = false)
        {
            Screen = screen;
            run = new RollMoveRun(screen.History);
            Model = RollModel.Build(screen.Score, 0, 0);
            var rows = isDrumStaff ? RollDrumRows.Build(screen.Score.Tracks[0].Staves[0], Model) : null;
            Context = new RollKeyContext(0, 0, 0, isDrumStaff, Eighth, false, rows);
        }

        public RunRig(string alphaTex, bool isDrumStaff = false)
            : this(new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], [])), isDrumStaff)
        {
        }

        public EditorScreen Screen { get; }

        public RollModel Model { get; private set; }

        public RollKeyContext Context { get; set; }

        public IReadOnlyList<SelectedItem> Selected { get; private set; } = [];

        public void Select(params long[] starts) =>
            Selected = starts.Select(start => RollKeyEdits.EditedNotes(Model).Single(note => note.Start == start).Item).ToList();

        public void SelectItem(SelectedItem item) => Selected = [item];

        public RollKeyEdit Time(int direction, bool byBeat = false) => RollKeyEdits.MoveInTime(Model, Selected, Context, direction, byBeat, run);

        public RollKeyEdit Pitch(int semitones) => RollKeyEdits.MoveInPitch(Model, Selected, Context, semitones, run);

        public EditResult Press(RollKeyEdit edit)
        {
            var command = edit.Step ?? edit.Command;
            Assert.NotNull(command);
            var result = Screen.Apply(command);
            if (result.Success)
            {
                Selected = command.Placed;
            }

            Model = RollModel.Build(Screen.Score, 0, 0);
            return result;
        }

        public void Done(RollKeyEdit edit)
        {
            var result = Press(edit);
            Assert.True(result.Success, result.Message);
        }

        public void Done(params int[] directions)
        {
            foreach (int direction in directions)
            {
                Done(Time(direction));
            }
        }

        public void Undo()
        {
            Assert.True(Screen.Undo().Success);
            Model = RollModel.Build(Screen.Score, 0, 0);
        }

        public void Redo()
        {
            Assert.True(Screen.Redo().Success);
            Model = RollModel.Build(Screen.Score, 0, 0);
        }

        public string Notes() => string.Join(" ", RollKeyEdits.EditedNotes(Model).Select(note => $"{note.Start}+{note.SoundTicks}:{note.Pitch}"));

        public Dictionary<string, string> Bytes() => EditTestHelper.SavedContent(Screen.Score);
    }

    [Theory]
    [InlineData(ThreeNotes)]
    [InlineData(Chord)]
    public void RightAndLeft_WithNotesAround_GiveTheSameBytes_InTwoUndoSteps(string song)
    {
        // In the chord only one of its two notes is selected: the other keeps its length.
        var rig = new RunRig(song);
        var before = EditTestHelper.SavedContent(rig.Screen.Score);
        var item = rig.Model.NotesIn(0, 1, FretThreeOnA, FretThreeOnA).Single(note => note.Start == 0).Item;
        rig.SelectItem(item);

        rig.Done(Forward, Back);

        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
        Assert.Equal([item], rig.Selected);
        Assert.Equal(2, rig.Screen.History.UndoSteps);
    }

    [Theory]
    [InlineData(":4 r 3.5 5.4 r |", false)]
    [InlineData("\\track \"P\" \\tuning piano :4 r c4 e4 r |", false)]
    [InlineData("\\track \"D\" \\instrument percussion :4 r 36 38 r |", true)]
    public void ANoteSteppedOverAQuarter_LeavesItWhole_AndGivesTheNotesOfOneDrag(string bars, bool isDrumStaff)
    {
        var stepped = new RunRig(Header + bars, isDrumStaff);
        stepped.Select(2 * Quarter);
        // The drag: one move by the whole distance.
        var dragged = new RunRig(Header + bars, isDrumStaff);
        dragged.Select(2 * Quarter);
        dragged.Context = dragged.Context with { GridStepTicks = 2 * Quarter };

        stepped.Done(Back, Back, Back, Back);
        dragged.Done(Back);

        Assert.Equal(dragged.Notes(), stepped.Notes());
        Assert.Contains(RollKeyEdits.EditedNotes(stepped.Model), note => note.Start == Quarter && note.SoundTicks == Quarter);
    }

    [Fact]
    public void ANoteThatStopsInsideALongNote_ShortensItOnce()
    {
        var rig = new RunRig(HalfAndQuarter);
        rig.Select(2 * Quarter);

        rig.Done(Back, Back, Forward);

        Assert.Equal($"0+{Quarter + Eighth}:48 {Quarter + Eighth}+{Quarter}:55", rig.Notes());
    }

    [Fact]
    public void ANoteOverABarLine_AndBack_GivesTheSameBytes()
    {
        var rig = new RunRig(LastBeatAndNextBar);
        var before = EditTestHelper.SavedContent(rig.Screen.Score);
        rig.Select(3 * Quarter);

        rig.Done(Forward, Forward);
        Assert.Equal($"{4 * Quarter}+{Quarter}:48 {4 * Quarter}+{Quarter}:55", rig.Notes());
        rig.Done(Back, Back);

        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
    }

    [Theory]
    [InlineData(1, 12)]
    [InlineData(12, 1)]
    public void UpAndDownTheSameDistance_GiveTheOldStringAndFret(int semitones, int presses)
    {
        var rig = new RunRig(HighOnTheLowString);
        var before = Assert.Single(RollKeyEdits.EditedNotes(rig.Model));
        rig.Select(0);

        for (int press = 0; press < presses; press++)
        {
            rig.Done(rig.Pitch(semitones));
        }

        Assert.NotEqual(before.StringNumber, Assert.Single(RollKeyEdits.EditedNotes(rig.Model)).StringNumber);
        for (int press = 0; press < presses; press++)
        {
            rig.Done(rig.Pitch(-semitones));
        }

        var after = Assert.Single(RollKeyEdits.EditedNotes(rig.Model));
        Assert.Equal((before.Pitch, before.StringNumber, before.Fret), (after.Pitch, after.StringNumber, after.Fret));
        Assert.Equal(2 * presses, rig.Screen.History.UndoSteps);
    }

    [Fact]
    public void FivePresses_UndoAndRedoOneByOne_GiveTheStateOfEachPress()
    {
        var rig = new RunRig(FourthBeat);
        var states = new List<Dictionary<string, string>> { rig.Bytes() };
        rig.Select(3 * Quarter);
        for (int press = 0; press < 5; press++)
        {
            rig.Done(Back);
            states.Add(rig.Bytes());
        }

        // The moved note ends where the next one starts; the one it passed is still a quarter.
        Assert.Equal($"{Eighth}+{Eighth}:55 {Quarter}+{Quarter}:48", rig.Notes());
        for (int press = 4; press >= 0; press--)
        {
            rig.Undo();
            Assert.Equal(states[press], rig.Bytes());
        }

        for (int press = 1; press <= 5; press++)
        {
            rig.Redo();
            Assert.Equal(states[press], rig.Bytes());
        }
    }

    [Fact]
    public void ANoteAboveTheTopFret_DoesNotStopAnArrowPressOfAnotherNote()
    {
        var rig = new RunRig(Header + ":4 27.1 3.5 r r |");
        var before = rig.Bytes();
        rig.Select(Quarter);

        rig.Done(Forward);

        Assert.Equal($"0+{Quarter}:91 {Quarter + Eighth}+{Quarter}:48", rig.Notes());
        rig.Done(Back);
        Assert.Equal(before, rig.Bytes());
    }

    [Fact]
    public void APressRefusedOnATakenPlace_LeavesThePressBefore_AndTheRunGoesOn()
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 3.5 5.5 r r | r r r r |");
        var rig = new RunRig(UnsureSongs.Open(score, UnsureSongs.NoteAt(score, 0, 0)));
        var before = EditTestHelper.SavedContent(rig.Screen.Score);
        // The place before the note that stays is the edge of the song, so there is nothing to pass it for.
        rig.Select(Quarter);
        rig.Done(Back);
        string afterOnePress = rig.Notes();

        var refused = rig.Press(rig.Time(Back));

        Assert.False(refused.Success);
        Assert.Equal(afterOnePress, rig.Notes());
        Assert.Equal(1, rig.Screen.History.UndoSteps);
        UnsureSongs.AssertMarked(rig.Screen, UnsureSongs.NoteAt(rig.Screen.Score, 0, 0));
        var cursorBeats = rig.Screen.Score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats);
        Assert.Contains(rig.Screen.Cursor.CurrentBeat, cursorBeats);
        rig.Done(Forward);
        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
    }

    [Fact]
    public void APressRefusedAtTheStartOfTheSong_LeavesThePressBefore_AndTheRunGoesOn()
    {
        var rig = new RunRig(Neighbours);
        var before = EditTestHelper.SavedContent(rig.Screen.Score);
        rig.Select(Quarter);
        rig.Done(Back, Back);

        var refused = rig.Time(Back);

        Assert.Null(refused.Command);
        Assert.Null(refused.Step);
        Assert.Equal("The notes are already at the start of the song.", refused.Message);
        rig.Done(Forward, Forward);
        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
        Assert.Equal(4, rig.Screen.History.UndoSteps);
    }

    [Fact]
    public void ShiftWithAnArrow_AddsABeatToTheSameRun()
    {
        var rig = new RunRig(FourthBeat);
        var before = EditTestHelper.SavedContent(rig.Screen.Score);
        rig.Select(3 * Quarter);

        rig.Done(Back);
        rig.Done(rig.Time(Back, byBeat: true));
        rig.Done(rig.Time(Back, byBeat: true));
        rig.Done(rig.Time(Forward, byBeat: true));
        rig.Done(rig.Time(Forward, byBeat: true));
        rig.Done(Forward);

        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
    }

    [Theory]
    [InlineData("edit", "0+1440:48 1920+960:55")]
    [InlineData("undo and redo", "0+1440:48 1920+960:55")]
    [InlineData("grid", "0+1440:48 2400+960:55")]
    [InlineData("selection", "480+1440:48 1920+960:55")]
    public void SomethingInBetween_StartsANewRun(string between, string expected)
    {
        var rig = new RunRig(HalfAndQuarter);
        rig.Select(2 * Quarter);
        rig.Done(Back);
        switch (between)
        {
            case "edit":
                Assert.True(rig.Screen.Apply(new SetBeatTextCommand(new BeatPosition(0, 0, 1, 0, 0), "x")).Success);
                break;
            case "undo and redo":
                rig.Undo();
                rig.Redo();
                break;
            case "grid":
                rig.Context = rig.Context with { GridStepTicks = Quarter };
                break;
            default:
                rig.Select(0, Quarter + Eighth);
                break;
        }

        // The long note was cut by the press before; in a new run it stays as it is now.
        rig.Done(Forward);

        Assert.Equal(expected, rig.Notes());
    }

    [Fact]
    public void ASlurThatAPressLeavesOnARest_IsBackWhenTheNoteIs()
    {
        var rig = new RunRig(SlurredThree);
        var slur = new SlurCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null), new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), null)], false);
        Assert.True(rig.Screen.Apply(slur).Success);
        var before = EditTestHelper.SavedContent(rig.Screen.Score);
        rig.Select(Quarter);

        foreach (int direction in new[] { Forward, Forward, Back, Back })
        {
            rig.Done(direction);
            var beats = rig.Screen.Score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).ToList();
            Assert.All(beats.Where(beat => beat.IsLegatoOrigin), beat => Assert.NotEmpty(beat.NextBeat!.Notes));
        }

        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
    }

    [Fact]
    public void ASlurAndTwoPresses_UndoneTwice_GiveTheStateOfEachPress()
    {
        var rig = new RunRig(SlurredThree);
        var slur = new SlurCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null), new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), null)], false);
        Assert.True(rig.Screen.Apply(slur).Success);
        var start = rig.Bytes();
        rig.Select(Quarter);
        rig.Done(Forward);
        var afterOne = rig.Bytes();
        rig.Done(Forward);

        rig.Undo();
        Assert.Equal(afterOne, rig.Bytes());
        rig.Undo();
        Assert.Equal(start, rig.Bytes());
    }

    [Theory]
    [InlineData("-1 -1 1 1")]
    [InlineData("-1 1 1 -1")]
    public void AnUnsureLongNote_ThatAnotherNotePassesInto_StaysUnsureAfterEveryPress(string directions)
    {
        var score = TestSongs.FromAlphaTex(HalfAndQuarter);
        var rig = new RunRig(UnsureSongs.Open(score, UnsureSongs.NoteAt(score, 0, 0)));
        rig.Select(2 * Quarter);

        foreach (string direction in directions.Split(' '))
        {
            rig.Done(int.Parse(direction, System.Globalization.CultureInfo.InvariantCulture));
            UnsureSongs.AssertMarked(rig.Screen, UnsureSongs.NoteAt(rig.Screen.Score, 0, 0));
        }
    }

    [Fact]
    public void AnUnsureNote_IsSureWhileItIsMoved_AndUnsureAgainBackInItsPlace()
    {
        var score = TestSongs.FromAlphaTex(HalfAndQuarter);
        var rig = new RunRig(UnsureSongs.Open(score, UnsureSongs.NoteAt(score, 0, 1)));
        rig.Select(2 * Quarter);
        var counts = new List<int> { rig.Screen.Review!.Left };

        foreach (int direction in new[] { Forward, Back, Forward, Forward, Back, Back })
        {
            rig.Done(direction);
            counts.Add(rig.Screen.Review!.Left);
        }

        Assert.Equal([1, 0, 1, 0, 0, 0, 1], counts);
        UnsureSongs.AssertMarked(rig.Screen, UnsureSongs.NoteAt(rig.Screen.Score, 0, 1));
        for (int press = 5; press >= 0; press--)
        {
            rig.Undo();
            Assert.Equal(counts[press], rig.Screen.Review!.Left);
        }

        for (int press = 1; press <= 6; press++)
        {
            rig.Redo();
            Assert.Equal(counts[press], rig.Screen.Review!.Left);
        }
    }

    [Fact]
    public void Left_PassesANeighbourOnTheSameString_AndBothKeepTheirLength()
    {
        var rig = new RunRig(Header + ":8 r 3.5 5.5 r r r r r |");
        rig.Select(Quarter);

        rig.Done(Back);

        Assert.Equal($"0+{Eighth}:{FretThreeOnA + 2} {Eighth}+{Eighth}:{FretThreeOnA}", rig.Notes());
        Assert.Equal(1, rig.Screen.History.UndoSteps);
    }

    [Fact]
    public void Left_WithTheFirstBeatTaken_IsRefused_AndChangesNothing()
    {
        var rig = new RunRig(Header + ":8 3.5 5.5 r r r r r r |");
        var before = EditTestHelper.SavedContent(rig.Screen.Score);
        rig.Select(Eighth);

        var edit = rig.Time(Back);

        Assert.False(edit.Command is not null && rig.Press(edit).Success);
        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
        Assert.Equal(0, rig.Screen.History.UndoSteps);
    }

    [Fact]
    public void TwoSelectedNotes_OfWhichOneMeetsATakenPlace_GoOnTogether()
    {
        var rig = new RunRig(Header + ":8 r 3.5 5.5 5.4 r r r r |");
        rig.Select(Quarter, Quarter + Eighth);

        rig.Done(Back);

        Assert.Equal(
            [0L, Eighth, Eighth],
            RollKeyEdits.EditedNotes(rig.Model).Select(note => note.Start));
    }

    [Theory]
    [InlineData(":4 (36 38) 42 r r |", true, 36, 42)]
    [InlineData("\\track \"P\" \\tuning piano :4 (c4 c#4) r r r |", false, 60, 62)]
    public void Up_PassesATakenDrumOrPitchOfTheSameBeat(string bars, bool isDrumStaff, int from, int to)
    {
        var rig = new RunRig(Header + (isDrumStaff ? "\\track \"D\" \\instrument percussion " : "") + bars, isDrumStaff);
        var item = RollKeyEdits.EditedNotes(rig.Model).Single(note => note.Start == 0 && note.Pitch == from).Item;
        rig.SelectItem(item);

        rig.Done(rig.Pitch(Semitone));

        Assert.Contains(RollKeyEdits.EditedNotes(rig.Model), note => note.Start == 0 && note.Pitch == to);
        Assert.Equal(2, RollKeyEdits.EditedNotes(rig.Model).Count(note => note.Start == 0));
    }

    [Theory]
    [InlineData("PianoRollViewModel.Keys.cs", "byBeat: false, MoveRun()")]
    [InlineData("PianoRollViewModel.Keys.cs", "byBeat: true, MoveRun()")]
    [InlineData("PianoRollViewModel.Scale.cs", "KeyContext(), semitones, MoveRun()")]
    public void TheArrowKeysOfTheRoll_PressTheRun(string file, string call) =>
        Assert.Contains(call, AppSource.File("ViewModels", file));

    [Theory]
    [InlineData(-40)]
    [InlineData(40)]
    public void ABeatLeft_WritesAnEarlyOrLateNoteOnBeatOne_AndItKeepsItsOffset(int offset)
    {
        var rig = new Rig(OneNote);
        NotePerformances.Set(
            ScoreFacts.AllNotes(rig.Screen.Score).Single(), new NotePerformance(OffsetTicks: offset));
        var item = RollModel.Build(rig.Screen.Score, 0, 0).NotesInBar(0).Single().Item;
        var model = RollModel.Build(rig.Screen.Score, 0, 0);

        rig.Apply(RollKeyEdits.MoveInTime(model, [item], rig.Context, Back, byBeat: true));

        var moved = Assert.Single(RollKeyEdits.EditedNotes(rig.Model));
        Assert.Equal((0L, (long)offset), (moved.WrittenStart, moved.Start));
    }
    [Fact]
    public void Insert_OfAHalfNoteOnTheLastQuarter_AddsOneBarAndTiesIntoIt_AsOneUndoStep()
    {
        var rig = new Rig(Empty);
        var before = EditTestHelper.SavedContent(rig.Screen.Score);
        const int LastQuarter = (4 * 4 * Quarter) - Quarter;

        rig.Apply(RollKeyEdits.Insert(rig.Model, rig.Context, LastQuarter, FretThreeOnA, 2 * Quarter));

        Assert.Equal(5, rig.Screen.Score.MasterBars.Count);
        Assert.True(rig.Screen.Score.Tracks[0].Staves[0].Bars[4].Voices[0].Beats[0].Notes[0].IsTieDestination);
        rig.Screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
    }

}
