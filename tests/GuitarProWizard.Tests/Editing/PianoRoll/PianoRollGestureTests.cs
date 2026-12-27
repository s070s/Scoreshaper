using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollGestureTests
{
    private const int Quarter = 960;
    private const int FretThreeOnA = 48;

    private const string FourBars = "r r r r | r r r r | r r r r | r r r r |";
    private const string Header = "\\title \"T\" . ";

    private const string Empty = Header + ":4 " + FourBars;
    private const string OneNote = Header + ":4 r 3.5 r r | r r r r | r r r r | r r r r |";
    private const string TwoSamePitch = Header + ":4 r 3.5 r 3.5 | r r r r | r r r r | r r r r |";
    private const string ThreeNotes = Header + ":4 3.5 5.4 3.5 r | r r r r | r r r r | r r r r |";
    private const string FaintSecondVoice =
        Header + "\\track \"A\" :4 r r r r | r r r r | r r r r | r r r r | \\voice :4 r r r 0.3 | r r r r | r r r r | r r r r |";
    private const string Drums = Header + "\\track \"Drums\" \\instrument percussion :4 36 38 42 49 | r r r r | r r r r | r r r r |";

    /// <summary>A screen, the roll model of its first staff, a viewport with 0.1 pixel per tick (a quarter is 96 px) and the gesture machine.</summary>
    private sealed class Rig
    {
        public Rig(string alphaTex, RollTool tool = RollTool.Pencil)
        {
            Screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
            Model = RollModel.Build(Screen.Score, 0, 0);
            View = new RollViewport { Width = 900, Height = 400 };
            View.SetSong(Model.Time);
            View.BeatWidth = 96;
            View.RowHeight = 14;
            View.TopPitch = 70;
            Gestures = new RollGestures(Model, View) { Tool = tool, GridStepTicks = 480, PencilTicks = Quarter };
        }

        public EditorScreen Screen { get; }

        public RollModel Model { get; private set; }

        public RollViewport View { get; }

        public RollGestures Gestures { get; }

        public double X(long tick) => View.XOf(tick) + 1;

        public double Y(int pitch) => View.YOf(pitch) + (View.RowHeight / 2);

        public RollAction? Click(long tick, int pitch, RollButton button = RollButton.Left, RollModifiers modifiers = RollModifiers.None, int clickCount = 1)
        {
            Gestures.Press(X(tick), Y(pitch), button, modifiers, clickCount);
            Gestures.Release(X(tick), Y(pitch));
            return Gestures.Finished;
        }

        /// <summary>Presses at the first point, moves through the middle to the second point and releases there.</summary>
        public RollAction? Drag(double fromX, double fromY, double toX, double toY, RollButton button = RollButton.Left, RollModifiers modifiers = RollModifiers.None)
        {
            Gestures.Press(fromX, fromY, button, modifiers, 1);
            Gestures.Move((fromX + toX) / 2, (fromY + toY) / 2, modifiers);
            Gestures.Move(toX, toY, modifiers);
            Gestures.Release(toX, toY);
            return Gestures.Finished;
        }

        public void Reread()
        {
            Model = RollModel.Build(Screen.Score, 0, 0);
            Gestures.Model = Model;
        }

        /// <summary>Applies the finished edit to the song and reads the model again; returns the edit.</summary>
        public RollEdit Apply(RollAction? action)
        {
            var edit = Assert.IsType<RollEdit>(action);
            var result = Screen.Apply(edit.Command);
            Assert.True(result.Success, result.Message);
            Model = RollModel.Build(Screen.Score, 0, 0);
            Gestures.Model = Model;
            return edit;
        }

        /// <summary>The notes of the edited voice as "start+length:pitch", in time order.</summary>
        public string Notes() => string.Join(
            " ",
            Enumerable.Range(0, Model.Time.BarCount)
                .SelectMany(Model.NotesInBar)
                .Where(note => !note.IsFaint)
                .Select(note => $"{note.Start}+{note.SoundTicks}:{note.Pitch}"));

        public SelectedItem ItemAt(long start, int pitch) =>
            Model.NotesIn(start, start + 1, pitch, pitch).Single(note => note.Start == start && !note.IsFaint).Item;
    }

    [Fact]
    public void Pencil_ClickOnEmptySpace_AddsANoteAtTheSnappedPlace()
    {
        var rig = new Rig(Empty);

        var edit = rig.Apply(rig.Click(1100, 60));

        Assert.Equal("960+480:60", rig.Notes());
        Assert.Equal("Add note", edit.Command.Description);
        Assert.Equal([60], rig.Gestures.Feedback.PitchesToHear);
    }

    [Fact]
    public void Pencil_DragRight_SetsTheSnappedLengthOfTheNewNote()
    {
        var rig = new Rig(Empty);

        rig.Apply(rig.Drag(rig.X(960), rig.Y(60), rig.X(2880), rig.Y(60)));

        Assert.Equal("960+1920:60", rig.Notes());
    }

    [Fact]
    public void Pencil_DragRight_ShowsAGhostAndTheTargetInTheStatus()
    {
        var rig = new Rig(Empty);

        rig.Gestures.Press(rig.X(960), rig.Y(60), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(rig.X(2880), rig.Y(60), RollModifiers.None);

        var ghost = Assert.Single(rig.Gestures.Feedback.Ghosts);
        Assert.Equal(new RollGhost(960, 1920, 60, false), ghost);
        Assert.Equal("C4 1.2", rig.Gestures.Feedback.Status);
        Assert.Equal(RollPointer.Pencil, rig.Gestures.Feedback.Pointer);
    }

    [Fact]
    public void Pencil_DragLeftOfTheStart_MakesTheShortestNote()
    {
        var rig = new Rig(Empty);

        rig.Gestures.Press(rig.X(1920), rig.Y(60), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(rig.X(1000), rig.Y(60), RollModifiers.None);

        Assert.Equal(60, Assert.Single(rig.Gestures.Feedback.Ghosts).Ticks);
    }

    [Fact]
    public void Pencil_WithAlt_KeepsTheExactTick()
    {
        var rig = new Rig(Empty);

        var edit = rig.Apply(rig.Click(1100, 60, modifiers: RollModifiers.Alt));

        Assert.Equal("Add note", edit.Command.Description);
        Assert.Equal("1110+480:60", rig.Notes());
    }

    [Fact]
    public void Pencil_DragOnANote_MovesItInTimeAndPitchKeepingItsString()
    {
        var rig = new Rig(OneNote);
        var before = rig.ItemAt(Quarter, FretThreeOnA);
        int stringBefore = rig.Model.Find(before)!.StringNumber!.Value;

        var edit = rig.Apply(rig.Drag(rig.X(Quarter) + 48, rig.Y(FretThreeOnA), rig.X(Quarter) + 48 + 96, rig.Y(FretThreeOnA + 2)));

        Assert.Equal("Move notes", edit.Command.Description);
        Assert.Equal("1920+960:50", rig.Notes());
        Assert.Equal(stringBefore, rig.Model.NotesInBar(0).Single().StringNumber);
    }

    [Fact]
    public void Pencil_NearlyVerticalDrag_KeepsTheStartExactly()
    {
        var rig = new Rig(OneNote);

        rig.Apply(rig.Drag(rig.X(Quarter) + 48, rig.Y(FretThreeOnA), rig.X(Quarter) + 48 + 7, rig.Y(FretThreeOnA + 3)));

        Assert.Equal("960+960:51", rig.Notes());
    }

    [Fact]
    public void Pencil_DragOnANoteOffTheGrid_KeepsItsPlaceInsideTheGrid()
    {
        var rig = new Rig(Empty);
        rig.Apply(rig.Click(1100, 60, modifiers: RollModifiers.Alt));

        rig.Apply(rig.Drag(rig.X(1100) + 40, rig.Y(60), rig.X(1100) + 40 + 96, rig.Y(60)));

        Assert.Equal("2070+480:60", rig.Notes());
    }

    [Fact]
    public void Pencil_ShiftDrag_CopiesTheNoteAndKeepsTheOriginal()
    {
        var rig = new Rig(OneNote);

        var edit = rig.Apply(rig.Drag(rig.X(Quarter) + 48, rig.Y(FretThreeOnA), rig.X(Quarter) + 48 + 96, rig.Y(FretThreeOnA), modifiers: RollModifiers.Shift));

        Assert.Equal("Copy notes", edit.Command.Description);
        Assert.Equal("960+960:48 1920+960:48", rig.Notes());
    }

    [Fact]
    public void Pencil_ShiftDrag_ShowsTheCopyPointer()
    {
        var rig = new Rig(OneNote);

        rig.Gestures.Press(rig.X(Quarter) + 48, rig.Y(FretThreeOnA), RollButton.Left, RollModifiers.Shift, 1);
        rig.Gestures.Move(rig.X(Quarter) + 48 + 96, rig.Y(FretThreeOnA), RollModifiers.Shift);

        Assert.Equal(RollPointer.Copy, rig.Gestures.Feedback.Pointer);
    }

    [Fact]
    public void Pencil_DragOnASelectedNote_MovesEverySelectedNote()
    {
        var rig = new Rig(TwoSamePitch);
        rig.Gestures.Selection = new HashSet<SelectedItem> { rig.ItemAt(Quarter, FretThreeOnA), rig.ItemAt(3 * Quarter, FretThreeOnA) };

        rig.Apply(rig.Drag(rig.X(Quarter) + 48, rig.Y(FretThreeOnA), rig.X(Quarter) + 48, rig.Y(FretThreeOnA + 1)));

        Assert.Equal("960+960:49 2880+960:49", rig.Notes());
    }

    [Fact]
    public void Pencil_DragOnTheStartEdge_MovesTheStartAndKeepsTheEnd()
    {
        var rig = new Rig(OneNote);

        var edit = rig.Apply(rig.Drag(rig.X(Quarter), rig.Y(FretThreeOnA), rig.X(1440), rig.Y(FretThreeOnA)));

        Assert.Equal("Resize note", edit.Command.Description);
        Assert.Equal("1440+480:48", rig.Notes());
    }

    [Fact]
    public void Pencil_DragOnTheEndEdge_ChangesTheLength()
    {
        var rig = new Rig(OneNote);

        rig.Apply(rig.Drag(rig.View.XOf(2 * Quarter) - 2, rig.Y(FretThreeOnA), rig.X(3 * Quarter), rig.Y(FretThreeOnA)));

        Assert.Equal("960+1920:48", rig.Notes());
    }

    [Fact]
    public void Pencil_OverAnEdge_ShowsTheResizePointer()
    {
        var rig = new Rig(OneNote);

        rig.Gestures.Move(rig.View.XOf(2 * Quarter) - 2, rig.Y(FretThreeOnA), RollModifiers.None);

        Assert.Equal(RollPointer.ResizeLeftRight, rig.Gestures.Feedback.Pointer);
    }

    [Fact]
    public void Select_DragOnEmptySpace_SelectsTheNotesTheBoxTouches()
    {
        var rig = new Rig(TwoSamePitch, RollTool.Select);

        var action = rig.Drag(rig.X(200), rig.Y(52), rig.X(3300), rig.Y(45));

        var select = Assert.IsType<RollSelect>(action);
        Assert.Equal(SelectionMode.New, select.Mode);
        Assert.Equal([rig.ItemAt(Quarter, FretThreeOnA), rig.ItemAt(3 * Quarter, FretThreeOnA)], select.Items);
    }

    [Fact]
    public void Select_BoxWithShift_AddsToTheSelection()
    {
        var rig = new Rig(TwoSamePitch, RollTool.Select);

        var action = rig.Drag(rig.X(200), rig.Y(52), rig.X(1500), rig.Y(45), modifiers: RollModifiers.Shift);

        var select = Assert.IsType<RollSelect>(action);
        Assert.Equal(SelectionMode.Add, select.Mode);
        Assert.Equal([rig.ItemAt(Quarter, FretThreeOnA)], select.Items);
    }

    [Fact]
    public void Select_BoxOverNoNote_TouchesNothing()
    {
        var rig = new Rig(TwoSamePitch, RollTool.Select);

        var action = rig.Drag(rig.X(200), rig.Y(66), rig.X(3300), rig.Y(60));

        Assert.Empty(Assert.IsType<RollSelect>(action).Items);
    }

    [Fact]
    public void Pencil_CtrlDrag_DrawsABoxInsteadOfAddingANote()
    {
        var rig = new Rig(TwoSamePitch);

        rig.Gestures.Press(rig.X(200), rig.Y(52), RollButton.Left, RollModifiers.Ctrl, 1);
        rig.Gestures.Move(rig.X(1500), rig.Y(45), RollModifiers.Ctrl);
        var box = rig.Gestures.Feedback.Box;
        rig.Gestures.Release(rig.X(1500), rig.Y(45));

        Assert.NotNull(box);
        Assert.Equal(rig.X(1500) - rig.X(200), box.Value.Width, 3);
        var select = Assert.IsType<RollSelect>(rig.Gestures.Finished);
        Assert.Equal([rig.ItemAt(Quarter, FretThreeOnA)], select.Items);
    }

    [Fact]
    public void Select_BoxStaysOnTheMusic_WhenTheRollScrollsDuringTheDrag()
    {
        var rig = new Rig(TwoSamePitch, RollTool.Select);
        double startX = rig.X(200);
        double startY = rig.Y(52);
        const double ScrolledPixels = 192;
        const double ScrolledRows = 28;

        rig.Gestures.Press(startX, startY, RollButton.Left, RollModifiers.None, 1);
        rig.View.ScrollBy(ScrolledPixels, ScrolledRows);
        rig.Gestures.Move(startX + 300, startY + 100, RollModifiers.None);
        var box = rig.Gestures.Feedback.Box;

        Assert.NotNull(box);
        Assert.Equal(startX - ScrolledPixels, box.Value.X, 3);
        Assert.Equal(startY - ScrolledRows, box.Value.Y, 3);
        Assert.Equal(300 + ScrolledPixels, box.Value.Width, 3);
        Assert.Equal(100 + ScrolledRows, box.Value.Height, 3);
    }

    [Fact]
    public void Select_ShiftClickOnANote_AddsItOrTakesItOut()
    {
        var rig = new Rig(OneNote, RollTool.Select);
        var item = rig.ItemAt(Quarter, FretThreeOnA);

        var added = Assert.IsType<RollSelect>(rig.Click(Quarter + 480, FretThreeOnA, modifiers: RollModifiers.Shift));
        rig.Gestures.Selection = new HashSet<SelectedItem> { item };
        var removed = Assert.IsType<RollSelect>(rig.Click(Quarter + 480, FretThreeOnA, modifiers: RollModifiers.Shift));

        Assert.Equal(SelectionMode.Add, added.Mode);
        Assert.Equal(SelectionMode.Subtract, removed.Mode);
        Assert.Equal([item], removed.Items);
    }

    [Fact]
    public void Pencil_CtrlClickOnANote_TogglesItWithoutAddingANote()
    {
        var rig = new Rig(OneNote);

        var action = rig.Click(Quarter + 480, FretThreeOnA, modifiers: RollModifiers.Ctrl);

        var select = Assert.IsType<RollSelect>(action);
        Assert.Equal(SelectionMode.Add, select.Mode);
        Assert.Equal([rig.ItemAt(Quarter, FretThreeOnA)], select.Items);
    }

    [Fact]
    public void Pencil_ClickOnANote_SelectsItAndAddsNothing()
    {
        var rig = new Rig(OneNote);

        var action = rig.Click(Quarter + 480, FretThreeOnA);

        var select = Assert.IsType<RollSelect>(action);
        Assert.Equal(SelectionMode.New, select.Mode);
        Assert.Equal([rig.ItemAt(Quarter, FretThreeOnA)], select.Items);
    }

    [Fact]
    public void Select_ClickOnEmptySpace_ClearsTheSelection()
    {
        var rig = new Rig(OneNote, RollTool.Select);

        Assert.IsType<RollClearSelection>(rig.Click(2000, 60));
    }

    [Fact]
    public void Select_DragOnANoteBody_MovesIt()
    {
        var rig = new Rig(OneNote, RollTool.Select);

        rig.Apply(rig.Drag(rig.X(Quarter) + 48, rig.Y(FretThreeOnA), rig.X(Quarter) + 48 + 96, rig.Y(FretThreeOnA)));

        Assert.Equal("1920+960:48", rig.Notes());
    }

    [Fact]
    public void RightDrag_OverTwoNotes_ErasesBothInOneCommand()
    {
        var rig = new Rig(TwoSamePitch);

        var edit = rig.Apply(rig.Drag(rig.X(100), rig.Y(FretThreeOnA), rig.X(3500), rig.Y(FretThreeOnA), RollButton.Right));

        Assert.Equal("Erase notes", edit.Command.Description);
        Assert.Equal("", rig.Notes());
    }

    [Fact]
    public void RightDrag_MarksTheNotesWithEraseGhosts()
    {
        var rig = new Rig(TwoSamePitch);

        rig.Gestures.Press(rig.X(100), rig.Y(FretThreeOnA), RollButton.Right, RollModifiers.None, 1);
        rig.Gestures.Move(rig.X(2000), rig.Y(FretThreeOnA), RollModifiers.None);

        Assert.Equal(RollPointer.Erase, rig.Gestures.Feedback.Pointer);
        Assert.Equal(new RollGhost(Quarter, Quarter, FretThreeOnA, true), Assert.Single(rig.Gestures.Feedback.Ghosts));
    }

    [Fact]
    public void EraseTool_ClickOnANote_ErasesIt()
    {
        var rig = new Rig(TwoSamePitch, RollTool.Erase);

        rig.Apply(rig.Click(Quarter + 480, FretThreeOnA));

        Assert.Equal("2880+960:48", rig.Notes());
    }

    [Fact]
    public void RightClick_OnANote_OpensItsMenu()
    {
        var rig = new Rig(OneNote);

        var action = rig.Click(Quarter + 480, FretThreeOnA, RollButton.Right);

        Assert.Equal(new RollOpenNoteMenu(rig.ItemAt(Quarter, FretThreeOnA)), action);
        Assert.Equal("960+960:48", rig.Notes());
    }

    [Fact]
    public void RightClick_OnEmptySpace_OpensTheEmptyMenuAndErasesNothing()
    {
        var rig = new Rig(OneNote);

        Assert.IsType<RollOpenEmptyMenu>(rig.Click(2400, 60, RollButton.Right));
    }

    [Fact]
    public void DoubleClick_OnEmptySpace_AddsANoteWithTheSelectTool()
    {
        var rig = new Rig(Empty, RollTool.Select);
        rig.Click(2000, 60);

        rig.Apply(rig.Click(2000, 60, clickCount: 2));

        Assert.Equal("1920+480:60", rig.Notes());
    }

    [Fact]
    public void DoubleClick_OnANote_SelectsEveryNoteOfThatPitchInTheBar()
    {
        var rig = new Rig(ThreeNotes);

        var action = rig.Click(480, FretThreeOnA, clickCount: 2);

        var select = Assert.IsType<RollSelect>(action);
        Assert.Equal(SelectionMode.New, select.Mode);
        Assert.Equal([rig.ItemAt(0, FretThreeOnA), rig.ItemAt(2 * Quarter, FretThreeOnA)], select.Items);
    }

    [Fact]
    public void QuickDoubleClick_WithThePencil_AddsOnlyOneNote()
    {
        var rig = new Rig(Empty);
        rig.Apply(rig.Click(1100, 60));

        var second = rig.Click(1100, 60, clickCount: 2);

        Assert.IsNotType<RollEdit>(second);
        Assert.Equal("960+480:60", rig.Notes());
    }

    [Fact]
    public void QuickDoubleClick_BeforeTheModelIsRead_DoesNotAddASecondNote()
    {
        var rig = new Rig(Empty);
        var first = rig.Click(1100, 60);

        var second = rig.Click(1100, 60, clickCount: 2);

        Assert.IsType<RollEdit>(first);
        Assert.Null(second);
    }

    [Fact]
    public void Press_MovedUnderTheThreshold_IsStillAClick()
    {
        var rig = new Rig(Empty);

        rig.Gestures.Press(rig.X(960), rig.Y(60), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(rig.X(960) + 3, rig.Y(60), RollModifiers.None);
        var ghostsWhileSmall = rig.Gestures.Feedback.Ghosts;
        rig.Gestures.Release(rig.X(960) + 3, rig.Y(60));

        Assert.Empty(ghostsWhileSmall);
        rig.Apply(rig.Gestures.Finished);
        Assert.Equal("960+480:60", rig.Notes());
    }

    [Fact]
    public void Press_MovedPastTheThreshold_IsADrag()
    {
        var rig = new Rig(Empty);

        rig.Gestures.Press(rig.X(960), rig.Y(60), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(rig.X(960) + 5, rig.Y(60), RollModifiers.None);

        Assert.Single(rig.Gestures.Feedback.Ghosts);
    }

    [Fact]
    public void Cancel_DuringADrag_GivesNothing()
    {
        var rig = new Rig(Empty);
        rig.Gestures.Press(rig.X(960), rig.Y(60), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(rig.X(2880), rig.Y(60), RollModifiers.None);

        rig.Gestures.Cancel();
        rig.Gestures.Release(rig.X(2880), rig.Y(60));

        Assert.Null(rig.Gestures.Finished);
        Assert.Empty(rig.Gestures.Feedback.Ghosts);
        Assert.False(rig.Gestures.IsActive);
    }

    [Fact]
    public void RightPress_DuringALeftDrag_CancelsIt()
    {
        var rig = new Rig(Empty);
        rig.Gestures.Press(rig.X(960), rig.Y(60), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(rig.X(2880), rig.Y(60), RollModifiers.None);

        rig.Gestures.Press(rig.X(2880), rig.Y(60), RollButton.Right, RollModifiers.None, 1);

        Assert.False(rig.Gestures.IsActive);
        Assert.Null(rig.Gestures.Finished);
    }

    [Fact]
    public void SecondButton_BeforeTheFirstIsReleased_IsIgnored()
    {
        var rig = new Rig(Empty);
        rig.Gestures.Press(rig.X(960), rig.Y(60), RollButton.Left, RollModifiers.None, 1);

        rig.Gestures.Press(rig.X(2880), rig.Y(60), RollButton.Middle, RollModifiers.None, 1);
        rig.Gestures.Release(rig.X(960), rig.Y(60));

        Assert.IsType<RollEdit>(rig.Gestures.Finished);
    }

    [Fact]
    public void FaintNote_IsNotPicked()
    {
        var rig = new Rig(FaintSecondVoice);

        var action = rig.Click(3 * Quarter + 480, 55);

        Assert.Equal("Add note", Assert.IsType<RollEdit>(action).Command.Description);
    }

    [Fact]
    public void DrumStaff_Pencil_IsForbiddenAndAddsNothing()
    {
        var rig = new Rig(Drums);
        rig.Gestures.IsDrumStaff = true;

        rig.Gestures.Move(rig.X(2000), rig.Y(60), RollModifiers.None);
        var hoverPointer = rig.Gestures.Feedback.Pointer;
        rig.Gestures.Press(rig.X(2000), rig.Y(60), RollButton.Left, RollModifiers.None, 1);
        var pressPointer = rig.Gestures.Feedback.Pointer;
        rig.Gestures.Release(rig.X(2000), rig.Y(60));

        Assert.Equal(RollPointer.Forbidden, hoverPointer);
        Assert.Equal(RollPointer.Forbidden, pressPointer);
        Assert.Null(rig.Gestures.Finished);
    }

    [Fact]
    public void DrumStaff_DragOnANote_DoesNotMoveIt()
    {
        var rig = new Rig(Drums, RollTool.Select);
        rig.Gestures.IsDrumStaff = true;
        var note = rig.Model.NotesInBar(0)[0];

        var action = rig.Drag(rig.X(note.Start) + 20, rig.Y(note.Pitch), rig.X(note.Start) + 120, rig.Y(note.Pitch + 2));

        Assert.Null(action);
    }

    [Fact]
    public void MiddleDrag_PansInAnyTool()
    {
        var rig = new Rig(Empty, RollTool.Erase);

        rig.Gestures.Press(300, 200, RollButton.Middle, RollModifiers.None, 1);
        rig.Gestures.Move(260, 230, RollModifiers.None);

        Assert.Equal((40.0, -30.0), rig.Gestures.Feedback.Pan);
        Assert.Equal(RollPointer.Pan, rig.Gestures.Feedback.Pointer);
        rig.Gestures.Release(260, 230);
        Assert.Null(rig.Gestures.Finished);
    }

    [Fact]
    public void Drag_NearAnEdgeOrBeyondIt_WantsAutoScroll()
    {
        var rig = new Rig(Empty);
        rig.Gestures.Press(rig.X(960), rig.Y(60), RollButton.Left, RollModifiers.None, 1);

        rig.Gestures.Move(rig.X(1500), rig.Y(60), RollModifiers.None);
        bool inMiddle = rig.Gestures.Feedback.WantsAutoScroll;
        rig.Gestures.Move(rig.View.Width - 5, rig.Y(60), RollModifiers.None);
        bool atRightEdge = rig.Gestures.Feedback.WantsAutoScroll;
        rig.Gestures.Move(rig.View.Width + 200, rig.Y(60), RollModifiers.None);
        bool beyond = rig.Gestures.Feedback.WantsAutoScroll;

        Assert.False(inMiddle);
        Assert.True(atRightEdge);
        Assert.True(beyond);
    }

    [Fact]
    public void MoveDrag_ChangingRows_AsksToHearTheNewPitchAndShowsItInTheStatus()
    {
        var rig = new Rig(OneNote);

        rig.Gestures.Press(rig.X(Quarter) + 48, rig.Y(FretThreeOnA), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(rig.X(Quarter) + 48, rig.Y(FretThreeOnA + 2), RollModifiers.None);
        var heard = rig.Gestures.Feedback.PitchesToHear;
        rig.Gestures.Move(rig.X(Quarter) + 48, rig.Y(FretThreeOnA + 2), RollModifiers.None);

        Assert.Equal([50], heard);
        Assert.Empty(rig.Gestures.Feedback.PitchesToHear);
        Assert.Equal("D3 1.2", rig.Gestures.Feedback.Status);
        Assert.Equal(new RollGhost(Quarter, Quarter, 50, false), Assert.Single(rig.Gestures.Feedback.Ghosts));
    }

    [Theory]
    [InlineData(55, -30, 0)]
    [InlineData(FretThreeOnA, 160, 127)]
    public void Move_AllTheWayToTheLowestRow_KeepsEveryPitchInRange(int grabbed, int draggedTo, int limit)
    {
        var rig = new Rig(ThreeNotes);
        rig.Gestures.Selection = new HashSet<SelectedItem> { rig.ItemAt(0, FretThreeOnA), rig.ItemAt(Quarter, 55) };
        long at = grabbed == FretThreeOnA ? 0 : Quarter;

        rig.Gestures.Press(rig.X(at) + 48, rig.Y(grabbed), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(rig.X(at) + 48, rig.Y(draggedTo), RollModifiers.None);

        var pitches = rig.Gestures.Feedback.Ghosts.Select(ghost => ghost.Pitch).Order().ToList();
        Assert.Equal(2, pitches.Count);
        Assert.Contains(limit, pitches);
        Assert.All(pitches, pitch => Assert.InRange(pitch, 0, 127));
        Assert.Equal(55 - FretThreeOnA, pitches[1] - pitches[0]);
    }

    [Fact]
    public void HoverPointers_FollowTheTool()
    {
        var rig = new Rig(OneNote, RollTool.Select);

        rig.Gestures.Move(rig.X(Quarter) + 48, rig.Y(FretThreeOnA), RollModifiers.None);
        var selectOnNote = rig.Gestures.Feedback.Pointer;
        rig.Gestures.Move(rig.X(2400), rig.Y(60), RollModifiers.None);
        var selectOnEmpty = rig.Gestures.Feedback.Pointer;
        rig.Gestures.Tool = RollTool.Erase;
        rig.Gestures.Move(rig.X(2400), rig.Y(60), RollModifiers.None);
        var erase = rig.Gestures.Feedback.Pointer;
        rig.Gestures.Tool = RollTool.Pencil;
        rig.Gestures.Move(rig.X(2400), rig.Y(60), RollModifiers.None);
        var pencil = rig.Gestures.Feedback.Pointer;

        Assert.Equal([RollPointer.Move, RollPointer.Arrow, RollPointer.Erase, RollPointer.Pencil], [selectOnNote, selectOnEmpty, erase, pencil]);
    }

    [Fact]
    public void Pencil_ClickAddsANoteTheLengthOfTheGridStep()
    {
        var rig = new Rig(Empty);
        rig.Gestures.GridStepTicks = 240;
        rig.Gestures.PencilTicks = 480;

        rig.Apply(rig.Click(100, 60));

        Assert.Equal("0+240:60", rig.Notes());
    }

    [Fact]
    public void Pencil_ClickWithAFreeGridAddsANoteTheLengthOfTheEditor()
    {
        var rig = new Rig(Empty);
        rig.Gestures.GridStepTicks = 0;
        rig.Gestures.PencilTicks = 480;

        rig.Apply(rig.Click(100, 60));

        Assert.Equal("110+480:60", rig.Notes());
    }

    [Theory]
    [InlineData(50, -50)]
    [InlineData(-40, 40)]
    public void Select_DragWithSnappingOff_BackOntoTheBeat_LeavesTheNoteWrittenThere(int offset, int move)
    {
        var rig = new Rig("\\title \"T\" . :4 r 0.6 r r |", RollTool.Select);
        NotePerformances.Set(ScoreFacts.AllNotes(rig.Screen.Score).Single(), new NotePerformance(OffsetTicks: offset));
        rig.Reread();
        rig.Gestures.Snaps = false;
        // A move shorter than a quarter of the grid step keeps the start: a 1/32 grid lets these few ticks through.
        rig.Gestures.GridStepTicks = 120;
        // Wide enough that a move of a few ticks is a drag and no click.
        rig.View.BeatWidth = 384;
        // The low E's row is inside the view.
        rig.View.TopPitch = 50;
        double grab = rig.X(Quarter + offset + 400);
        double released = grab + rig.View.XOf(move) - rig.View.XOf(0);

        rig.Apply(rig.Drag(grab, rig.Y(40), released, rig.Y(40)));

        var note = rig.Model.NotesInBar(0).Single();
        Assert.Equal((Quarter, Quarter), (note.WrittenStart, note.Start));
    }

    [Fact]
    public void TheDragText_NamesTheWrittenPitch_WhenTheRowsShowIt()
    {
        var rig = new Rig("\\title \"T\" . :4 r r r r |");
        rig.Gestures.PitchLabelShift = 2;

        rig.Gestures.Press(rig.X(0), rig.Y(60), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(rig.X(1920), rig.Y(60), RollModifiers.None);

        Assert.StartsWith("D4 ", rig.Gestures.Feedback.Status);
    }

    // ----- A drag that changes nothing keeps the selection (SS-QB9-C10-C07) -----

    private static (Rig Rig, List<SelectedItem> Three) ThreeSelected()
    {
        var rig = new Rig(ThreeNotes);
        List<SelectedItem> three = [rig.ItemAt(0, 48), rig.ItemAt(Quarter, 55), rig.ItemAt(2 * Quarter, 48)];
        rig.Gestures.Selection = three.ToHashSet();
        return (rig, three);
    }

    [Fact]
    public void ADragThereAndBack_OfASelectedNote_KeepsTheSelection()
    {
        var (rig, _) = ThreeSelected();
        double x = rig.X(100);
        double y = rig.Y(48);

        rig.Gestures.Press(x, y, RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(x + 200, y, RollModifiers.None);
        rig.Gestures.Move(x, y, RollModifiers.None);
        rig.Gestures.Release(x, y);

        Assert.Null(rig.Gestures.Finished);
    }

    [Fact]
    public void AShortDragOfTenPixels_OfASelectedNote_KeepsTheSelection()
    {
        var (rig, _) = ThreeSelected();

        var action = rig.Drag(rig.X(100), rig.Y(48), rig.X(100) + 10, rig.Y(48));

        Assert.Null(action);
    }

    [Fact]
    public void AResizeThatComesBack_KeepsTheSelection()
    {
        var (rig, _) = ThreeSelected();
        double x = rig.X(Quarter) - 3;
        double y = rig.Y(48);

        rig.Gestures.Press(x, y, RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(x + 200, y, RollModifiers.None);
        rig.Gestures.Move(x, y, RollModifiers.None);
        rig.Gestures.Release(x, y);

        Assert.Null(rig.Gestures.Finished);
    }

    [Fact]
    public void AShortDragOfANoteThatWasNotSelected_SelectsIt()
    {
        var (rig, three) = ThreeSelected();
        rig.Gestures.Selection = new HashSet<SelectedItem> { three[1] };

        var action = rig.Drag(rig.X(100), rig.Y(48), rig.X(100) + 10, rig.Y(48));

        var select = Assert.IsType<RollSelect>(action);
        Assert.Equal([three[0]], select.Items);
    }

    [Fact]
    public void APlainClickOnOneOfSelectedNotes_StillSelectsOnlyThatOne()
    {
        var (rig, three) = ThreeSelected();

        var action = rig.Click(100, 48);

        Assert.Equal([three[0]], Assert.IsType<RollSelect>(action).Items);
    }

    private const string TwoBarsInThree = Header + "\\ts 3 4 :4 r r r | r r r |";

    // The narrowest view shows just the song, so the room behind it is reached by scrolling to the second bar.
    private static Rig RigBehindTheSong(RollTool tool)
    {
        var rig = new Rig(TwoBarsInThree, tool);
        rig.Gestures.GridStepTicks = 1920;
        rig.View.ScrollTick = rig.Model.Time.BarStart(1);
        return rig;
    }

    [Fact]
    public void Pencil_ClickBehindTheSong_InThreeFourOnHalves_StartsTheAddedBar()
    {
        var rig = RigBehindTheSong(RollTool.Pencil);
        long songEnd = rig.Model.Time.SongEnd;

        rig.Apply(rig.Click(songEnd + 100, 60));

        var note = rig.Model.NotesInBar(2).Single();
        Assert.Equal(songEnd, note.WrittenStart);
    }

    [Fact]
    public void Brush_BehindTheSong_InThreeFourOnHalves_PaintsNothing()
    {
        var rig = RigBehindTheSong(RollTool.Brush);

        var action = rig.Click(rig.Model.Time.SongEnd + 100, 60);

        Assert.Null(action);
    }

    [Theory]
    [InlineData(-40)]
    [InlineData(40)]
    public void Select_DragFarBeforeTheSong_WritesAnEarlyOrLateNoteOnBeatOne(int offset)
    {
        var rig = new Rig(Header + ":4 r r 0.6 2.6 |", RollTool.Select);
        foreach (var played in ScoreFacts.AllNotes(rig.Screen.Score))
        {
            NotePerformances.Set(played, new NotePerformance(OffsetTicks: offset));
        }

        rig.Reread();
        rig.View.TopPitch = 50;
        rig.Gestures.Selection = rig.Model.NotesInBar(0).Select(note => note.Item).ToHashSet();
        double grab = rig.X(1920 + offset + 200);

        rig.Apply(rig.Drag(grab, rig.Y(40), grab - rig.View.XOf(3000) + rig.View.XOf(0), rig.Y(40)));

        Assert.Equal([0L, 960L], rig.Model.NotesInBar(0).Select(note => note.WrittenStart).Order());
    }

    // ----- A shaky click (R15-S20-001) -----

    [Theory]
    [InlineData(0, -5)]
    [InlineData(5, 0)]
    [InlineData(-5, 0)]
    public void Pencil_AShakyClick_PutsANoteOfOneGridStep(int movedX, int movedY)
    {
        var rig = new Rig(Empty);
        rig.Gestures.GridStepTicks = Quarter;

        rig.Apply(rig.Drag(rig.X(1280), rig.Y(60), rig.X(1280) + movedX, rig.Y(60) + movedY));

        Assert.Equal("960+960:60", rig.Notes());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Pencil_AShakyClickWithoutSnapping_PutsANoteOfOneGridStepAtTheExactPlace(bool isAltHeld)
    {
        var rig = new Rig(Empty);
        rig.Gestures.GridStepTicks = Quarter;
        rig.Gestures.Snaps = isAltHeld;
        var modifiers = isAltHeld ? RollModifiers.Alt : RollModifiers.None;

        rig.Apply(rig.Drag(rig.X(1280), rig.Y(60), rig.X(1280) + 3, rig.Y(60) - 5, modifiers: modifiers));

        Assert.Equal("1290+960:60", rig.Notes());
    }

    [Fact]
    public void Pencil_AFreeDragOfTwentyPixels_KeepsItsExactLength()
    {
        var rig = new Rig(Empty);
        rig.Gestures.GridStepTicks = Quarter;

        rig.Apply(rig.Drag(rig.X(1280), rig.Y(60), rig.X(1280) + 20, rig.Y(60), modifiers: RollModifiers.Alt));

        Assert.Equal("1290+200:60", rig.Notes());
    }

    [Fact]
    public void Pencil_DragIntoTheSecondHalfOfTheNextStep_GivesTwoSteps()
    {
        var rig = new Rig(Empty);
        rig.Gestures.GridStepTicks = Quarter;

        rig.Apply(rig.Drag(rig.X(1280), rig.Y(60), rig.X(2520), rig.Y(60)));

        Assert.Equal("960+1920:60", rig.Notes());
    }

    [Fact]
    public void Pencil_TheLastCellOfASevenEightBar_DraggedToTheBarLine_KeepsItsShortLength()
    {
        var rig = new Rig(Header + "\\ts 7 8 :8 r r r r r r r |");
        rig.Gestures.GridStepTicks = Quarter;

        rig.Apply(rig.Drag(rig.X(2980), rig.Y(60), rig.X(3360), rig.Y(60)));

        Assert.Equal("2880+480:60", rig.Notes());
    }

    [Fact]
    public void Pencil_AShakyClickOnTheEndOfATripletNote_OnlySelectsIt()
    {
        var rig = new Rig(Header + ":8 3.5 {tu 3} 5.5 {tu 3} 7.5 {tu 3} r r r r r |");
        rig.Gestures.GridStepTicks = 240;
        double end = rig.X(320) - 4;

        var action = rig.Drag(end, rig.Y(FretThreeOnA), end, rig.Y(FretThreeOnA) - 5);

        Assert.Equal([rig.ItemAt(0, FretThreeOnA)], Assert.IsType<RollSelect>(action).Items);
    }

    // ----- Below the lowest row there is no note (SS-QB9-C11-C01) -----

    /// <summary>A roll so high that every row fits, with room left under the lowest one.</summary>
    private static (Rig Rig, double Below) RigWithRoomBelow(bool isFolded, RollTool tool, string song = Empty)
    {
        var rig = new Rig(song, tool);
        rig.View.Height = 900;
        rig.View.RowHeight = RollViewport.MinRowHeight;
        if (isFolded)
        {
            rig.View.FoldTo(RollFold.Of(RollScale.MajorOn(0)));
        }

        double below = rig.View.YOfValue(-1) + 3;
        Assert.InRange(below, RollViewport.RulerHeight, rig.View.Height - 1);
        return (rig, below);
    }

    [Theory]
    [InlineData(false, RollTool.Pencil, 1)]
    [InlineData(true, RollTool.Pencil, 1)]
    [InlineData(false, RollTool.Brush, 1)]
    [InlineData(true, RollTool.Brush, 1)]
    [InlineData(false, RollTool.Stamp, 1)]
    [InlineData(true, RollTool.Stamp, 1)]
    [InlineData(false, RollTool.Select, 2)]
    [InlineData(true, RollTool.Select, 2)]
    public void AClickBelowTheLastRow_HasNoNoteUnderIt_AndAddsNothing(bool isFolded, RollTool tool, int clickCount)
    {
        var (rig, below) = RigWithRoomBelow(isFolded, tool);
        double x = rig.X(2 * Quarter);

        rig.Gestures.Move(x, below, RollModifiers.None);
        var pointer = rig.Gestures.Feedback.Pointer;
        rig.Gestures.Press(x, below, RollButton.Left, RollModifiers.None, clickCount);
        rig.Gestures.Release(x, below);
        var hit = RollHitTest.At(rig.Model, rig.View, x, below);

        Assert.Equal(-1, hit.Pitch);
        Assert.Null(hit.Note);
        Assert.Null(rig.Gestures.Finished);
        Assert.Null(rig.Gestures.NewNotePitchAt(x, below, RollButton.Left, RollModifiers.None, clickCount));
        Assert.Equal(tool == RollTool.Select ? RollPointer.Arrow : RollPointer.Forbidden, pointer);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClickOnTheLastRow_StillWritesItsNote(bool isFolded)
    {
        var (rig, _) = RigWithRoomBelow(isFolded, RollTool.Pencil);

        var action = rig.Click(2 * Quarter, 0);

        Assert.IsType<RollEdit>(action);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADragOfANoteIntoTheRoomBelow_StopsAtTheLowestRow(bool isFolded)
    {
        var (rig, below) = RigWithRoomBelow(isFolded, RollTool.Pencil, OneNote);
        double x = rig.X(Quarter) + 40;

        rig.Gestures.Press(x, rig.Y(FretThreeOnA), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(x, below, RollModifiers.None);

        Assert.Equal(0, Assert.Single(rig.Gestures.Feedback.Ghosts).Pitch);
    }

    [Fact]
    public void TheStatusLine_NamesNoNoteBelowTheLastRow()
    {
        string source = AppSource.File("ViewModels", "PianoRollViewModel.cs");

        Assert.Contains("if (pitch < 0)", AppSource.Method(source, "private string PitchName(int pitch, long tick)"));
    }

}
