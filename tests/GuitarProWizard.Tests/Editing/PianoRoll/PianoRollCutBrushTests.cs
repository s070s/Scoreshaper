using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>The Cut tool (FR-B08, FR-B10, FR-B35) and the Brush tool (FR-B11, FR-B34) of the roll's mouse machine (SS-PR-S2-02).</summary>
public class PianoRollCutBrushTests
{
    private const int Quarter = 960;
    private const int Eighth = 480;
    private const int A3 = 48;
    private const int D4 = 50;
    private const int E4 = 52;
    private const int Kick = 36;
    private const int Snare = 38;
    private const int Crash = 49;

    private const string Header = "\\title \"T\" . ";
    private const string RestBars = "| r.1 | r.1 | r.1 |";
    private const string HalfNote = Header + ":2 3.5 r " + RestBars;
    private const string TiedHalfNote = Header + ":4 3.5 -.5 r r " + RestBars;
    private const string ChordNote = Header + ":2 (3.5 5.4) r " + RestBars;
    private const string ThreeWholeNotes = Header + ":1 (3.5 0.4 12.6) " + RestBars;
    private const string Empty = Header + ":1 r " + RestBars;
    private const string OneBar = Header + ":1 r |";
    private const string NoteAtQuarter = Header + ":4 r 3.5 r r " + RestBars;
    private const string Drums = Header + "\\track \"Drums\" \\instrument percussion :4 36 38 42 49 " + RestBars;

    /// <summary>A screen, the roll model of its first staff, a viewport of 0.1 pixel per tick (a quarter is 96 px) and the gesture machine on a 1/8 grid.</summary>
    private sealed class Rig
    {
        public Rig(string alphaTex, RollTool tool, bool isDrums = false, Action<Score>? prepare = null)
        {
            Screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
            prepare?.Invoke(Screen.Score);
            View = new RollViewport { Width = 900, Height = 400 };
            Gestures = new RollGestures(Reload(), View) { Tool = tool, GridStepTicks = Eighth, PencilTicks = Quarter, IsDrumStaff = isDrums };
            View.BeatWidth = 96;
            View.RowHeight = 14;
            if (!isDrums)
            {
                View.TopPitch = 70;
            }
        }

        public EditorScreen Screen { get; }

        public RollModel Model { get; private set; } = null!;

        public RollViewport View { get; }

        public RollGestures Gestures { get; }

        public double X(long tick) => View.XOf(tick) + 1;

        public double Y(int pitch) => View.YOf(pitch) + (View.RowHeight / 2);

        /// <summary>Reads the model again after an edit, as the App does; a drum staff also gets its rows.</summary>
        public RollModel Reload()
        {
            Model = RollModel.Build(Screen.Score, 0, 0);
            if (Screen.Score.Tracks[0].Staves[0].IsPercussion)
            {
                View.DrumRows = RollDrumRows.Build(Screen.Score.Tracks[0].Staves[0], Model, false);
            }

            View.SetSong(Model.Time);
            if (Gestures is not null)
            {
                Gestures.Model = Model;
            }

            return Model;
        }

        public RollAction? Click(long tick, int pitch, RollModifiers modifiers = RollModifiers.None)
        {
            Gestures.Press(X(tick), Y(pitch), RollButton.Left, modifiers, 1);
            Gestures.Release(X(tick), Y(pitch));
            return Gestures.Finished;
        }

        /// <summary>Presses at the first point, moves through the points and releases at the last one.</summary>
        public RollAction? Stroke(RollModifiers modifiers, params (long Tick, int Pitch)[] points)
        {
            Gestures.Press(X(points[0].Tick), Y(points[0].Pitch), RollButton.Left, modifiers, 1);
            foreach (var point in points.Skip(1))
            {
                Gestures.Move(X(point.Tick), Y(point.Pitch), modifiers);
            }

            Gestures.Release(X(points[^1].Tick), Y(points[^1].Pitch));
            return Gestures.Finished;
        }

        public RollEdit Apply(RollAction? action)
        {
            var edit = Assert.IsType<RollEdit>(action);
            var result = Screen.Apply(edit.Command);
            Assert.True(result.Success, result.Message);
            Reload();
            return edit;
        }

        /// <summary>The notes of the edited voice as "start+length:pitch", by start and pitch.</summary>
        public string Notes() => string.Join(
            " ",
            Enumerable.Range(0, Model.Time.BarCount)
                .SelectMany(Model.NotesInBar)
                .Where(note => !note.IsFaint)
                .OrderBy(note => note.Start)
                .ThenBy(note => note.Pitch)
                .Select(note => $"{note.Start}+{note.SoundTicks}:{note.Pitch}"));

        public List<RollNote> NoteList() =>
            [.. Enumerable.Range(0, Model.Time.BarCount).SelectMany(Model.NotesInBar).Where(note => !note.IsFaint).OrderBy(note => note.Start).ThenBy(note => note.Pitch)];
    }

    // ----- Cut: where (FR-B08) -----

    [Fact]
    public void Cut_ClickInTheMiddleOfANote_SplitsItAtTheSnappedMouseTime()
    {
        var rig = new Rig(HalfNote, RollTool.Cut);

        var edit = rig.Apply(rig.Click(1000, A3));

        Assert.Equal($"0+{Quarter}:48 {Quarter}+{Quarter}:48", rig.Notes());
        Assert.Equal("Cut note", edit.Command.Description);
    }

    [Fact]
    public void Cut_ClickOnAGridPoint_SplitsThereAndAnEdgeSnapMakesNoCut()
    {
        var rig = new Rig(HalfNote, RollTool.Cut);

        Assert.Equal(RollGestures.CutOnTheEdgeSentence, Assert.IsType<RollMessage>(rig.Click(40, A3)).Text);
        rig.Apply(rig.Click(Eighth, A3));

        Assert.Equal($"0+{Eighth}:48 {Eighth}+{3 * Eighth}:48", rig.Notes());
    }

    [Fact]
    public void Cut_WithAltOrSnapOff_SplitsAtTheExactTick()
    {
        var rig = new Rig(HalfNote, RollTool.Cut);

        rig.Apply(rig.Click(1000, A3, RollModifiers.Alt));

        Assert.Equal("0+1010:48 1010+910:48", rig.Notes());
    }

    [Fact]
    public void Cut_ATiedChain_IsOneNoteAndIsSplitAsOne()
    {
        var rig = new Rig(TiedHalfNote, RollTool.Cut);
        Assert.Equal("0+1920:48", rig.Notes());

        rig.Apply(rig.Click(Eighth * 2, A3));

        Assert.Equal($"0+{Quarter}:48 {Quarter}+{Quarter}:48", rig.Notes());
    }

    [Fact]
    public void Cut_DragAcrossSeveralNotes_SlicesEveryNoteTheLineCrosses_AsOneUndoStep()
    {
        var rig = new Rig(Header + ":4 3.5 5.5 7.5 r " + RestBars, RollTool.Cut);
        var edit = Assert.IsType<RollEdit>(rig.Stroke(RollModifiers.None, (100, 47), (2900, 53)));
        EditTestHelper.AssertUndoRestoresBytes(rig.Screen.Score, edit.Command);

        rig.Apply(edit);

        Assert.Equal($"0+{Eighth}:48 {Eighth}+{Eighth}:48 {Quarter}+{Eighth}:50 {Quarter + Eighth}+{Eighth}:50 {2 * Quarter}+{Eighth}:52 {2 * Quarter + Eighth}+{Eighth}:52", rig.Notes());
        Assert.Equal("Cut notes", edit.Command.Description);
    }

    [Fact]
    public void Cut_APressOnEmptySpaceAndADragThatMissesEveryNote_DoesNothing()
    {
        var rig = new Rig(HalfNote, RollTool.Cut);

        Assert.Null(rig.Click(2400, A3));
        Assert.Null(rig.Stroke(RollModifiers.None, (2400, 60), (3400, 60)));
    }

    // ----- Cut: what is left out is named (SS-QB7-C10-C04) -----

    [Fact]
    public void Cut_ClickNearTheEdgeOfAQuarter_SaysSo_AndNearerTheGridLineCuts()
    {
        var rig = new Rig(Header + ":4 3.5 r r r " + RestBars, RollTool.Cut);

        Assert.Equal(RollGestures.CutOnTheEdgeSentence, Assert.IsType<RollMessage>(rig.Click(200, A3)).Text);
        rig.Apply(rig.Click(300, A3));

        Assert.Equal($"0+{Eighth}:48 {Eighth}+{Eighth}:48", rig.Notes());
    }

    [Theory]
    [InlineData(":8 3.5 r r r r r r r ", "This note is not longer than the grid step: choose a smaller grid or hold Alt.")]
    [InlineData(":8 3.5 {tu 3} 3.5 {tu 3} 3.5 {tu 3} :4 r r r ", "Notes of a tuplet cannot be cut here: make them plain first (the tuplet button in the score).")]
    public void Cut_ANoteThatCannotBeCut_SaysWhy_OnAClickAndUnderThePointer(string bar, string sentence)
    {
        var rig = new Rig(Header + bar + RestBars, RollTool.Cut);

        rig.Gestures.Move(rig.X(100), rig.Y(A3), RollModifiers.None);
        Assert.Equal(sentence, rig.Gestures.Feedback.Status);
        Assert.Equal(sentence, Assert.IsType<RollMessage>(rig.Click(100, A3)).Text);
    }

    [Fact]
    public void Cut_ADragOverPlainNotesAndATupletNote_CutsThePlainOnes_AndCountsTheOneLeftOut()
    {
        var rig = new Rig(Header + ":4 3.5 5.5 :8 r {tu 3} 7.5 {tu 3} r {tu 3} :4 r " + RestBars, RollTool.Cut);

        var edit = Assert.IsType<RollEdit>(rig.Stroke(RollModifiers.None, (100, 47), (2900, 53)));

        Assert.Equal("Skipped 1 note of a tuplet.", edit.LeftOut);
        rig.Apply(edit);
        Assert.StartsWith($"0+{Eighth}:48 {Eighth}+{Eighth}:48 {Quarter}+{Eighth}:50 {Quarter + Eighth}+{Eighth}:50", rig.Notes());
    }

    // ----- The path of a drag while the roll scrolls (SS-QB-C13-B17) -----

    private const int Scrolled = 480;

    /// <summary>Presses at the tick, moves to the right edge, scrolls the view on and moves again with the pointer where it was, as auto-scroll does.</summary>
    private static RollAction? StrokeWhileScrolling(Rig rig, double fromX, double toX, double y)
    {
        rig.Gestures.Press(fromX, y, RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(toX, y, RollModifiers.None);
        for (int step = 0; step < 3; step++)
        {
            rig.View.ScrollTick += Scrolled;
            rig.Gestures.Move(toX, y, RollModifiers.None);
        }

        rig.Gestures.Release(toX, y);
        return rig.Gestures.Finished;
    }

    [Fact]
    public void Brush_PaintsEveryCellThatScrollsByUnderAStillPointer()
    {
        var rig = new Rig(Empty, RollTool.Brush);
        rig.Gestures.GridStepTicks = Eighth / 2;
        double edge = rig.View.Width - 2;
        long lastTick = rig.View.TickAt(edge) + (3 * Scrolled);

        var edit = Assert.IsType<RollEdit>(StrokeWhileScrolling(rig, rig.X(0), edge, rig.Y(A3)));

        Assert.Equal((int)(lastTick / (Eighth / 2)) + 1, edit.Command.Additions.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(60)]
    public void Erase_TakesTheNoteThatScrolledBy_AlsoWithThePointerOutsideTheGrid(int beyondTheEdge)
    {
        // A sixteenth that is right of the view at the press and left of the pointer after one scroll step.
        var rig = new Rig(Header + ":1 r | r | :16 r r r r r r r r r r 3.5 r r r r r |" + RestBars, RollTool.Erase);
        double edge = rig.View.Width - 2;
        long noteStart = (2 * 3840) + (10 * 240);
        rig.View.ScrollTick = noteStart - rig.View.TickAt(edge) - 100;

        rig.Apply(StrokeWhileScrolling(rig, edge - 200, rig.View.Width - 1 + beyondTheEdge, rig.Y(A3)));

        Assert.Equal("", rig.Notes());
    }

    [Theory]
    [InlineData(RollTool.Cut, 0)]
    [InlineData(RollTool.Cut, 60)]
    [InlineData(RollTool.Erase, 60)]
    public void CutAndErase_TakeTheNoteOnARowThatScrolledBy(RollTool tool, int beyondTheEdge)
    {
        var rig = new Rig(HalfNote, tool);
        rig.View.TopPitch = 90;
        double x = rig.X(Quarter);
        double below = rig.View.Height - 1 + beyondTheEdge;

        rig.Gestures.Press(x, rig.Y(80), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(x, below, RollModifiers.None);
        for (int step = 0; step < 3; step++)
        {
            rig.View.TopPitch -= 10;
            rig.Gestures.Move(x, below, RollModifiers.None);
        }

        rig.Gestures.Release(x, below);
        rig.Apply(rig.Gestures.Finished);

        // Cut leaves the two halves, Erase nothing.
        Assert.Equal(tool == RollTool.Cut ? 2 : 0, rig.Notes().Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    // ----- Cut: keep one half (FR-B10) -----

    [Fact]
    public void Cut_CtrlOnRelease_DeletesThePartAfterTheCut()
    {
        var rig = new Rig(HalfNote, RollTool.Cut);

        rig.Apply(rig.Click(Quarter, A3, RollModifiers.Ctrl));

        Assert.Equal($"0+{Quarter}:48", rig.Notes());
    }

    [Fact]
    public void Cut_ShiftOnRelease_DeletesThePartBeforeTheCut()
    {
        var rig = new Rig(HalfNote, RollTool.Cut);

        rig.Apply(rig.Click(Quarter, A3, RollModifiers.Shift));

        Assert.Equal($"{Quarter}+{Quarter}:48", rig.Notes());
    }

    [Fact]
    public void Cut_TheKeyHeldWhenTheButtonIsLetGoCounts_NotTheKeyAtThePress()
    {
        var rig = new Rig(HalfNote, RollTool.Cut);

        rig.Gestures.Press(rig.X(Quarter), rig.Y(A3), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(rig.X(Quarter), rig.Y(A3), RollModifiers.Ctrl);
        rig.Gestures.Release(rig.X(Quarter), rig.Y(A3));
        rig.Apply(rig.Gestures.Finished);

        Assert.Equal($"0+{Quarter}:48", rig.Notes());
    }

    [Fact]
    public void Cut_CtrlAndShiftTogether_KeepBothHalves_AndASlicedDragKeepsOneHalfOfEachNote()
    {
        var both = new Rig(HalfNote, RollTool.Cut);
        both.Apply(both.Click(Quarter, A3, RollModifiers.Ctrl | RollModifiers.Shift));
        Assert.Equal($"0+{Quarter}:48 {Quarter}+{Quarter}:48", both.Notes());

        var many = new Rig(ThreeWholeNotes, RollTool.Cut);
        many.Apply(many.Stroke(RollModifiers.Shift, (Quarter, 53), (Quarter, 47)));
        Assert.Equal($"{Quarter}+2880:48 {Quarter}+2880:50 {Quarter}+2880:52", many.Notes());
    }

    [Fact]
    public void Cut_ShowsWhatItWillDeleteAsErasedGhosts_WhileTheKeyIsHeld()
    {
        var rig = new Rig(HalfNote, RollTool.Cut);

        rig.Gestures.Press(rig.X(Quarter), rig.Y(A3), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(rig.X(Quarter), rig.Y(A3) + 6, RollModifiers.Ctrl);

        Assert.Contains(new RollGhost(Quarter, Quarter, A3, true), rig.Gestures.Feedback.Ghosts);
        Assert.Equal(RollPointer.Cut, rig.Gestures.Feedback.Pointer);
        Assert.Equal("Cut 1 note", rig.Gestures.Feedback.Status);
    }

    // ----- Cut: settings kept (FR-B35) -----

    [Fact]
    public void Cut_BothHalvesKeepTheVelocityTheOffsetAndTheTechniques()
    {
        var rig = new Rig(Header + ":2 3.5 {pm} r " + RestBars, RollTool.Cut, prepare: score =>
        {
            var note = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
            NotePerformances.Set(note, (NotePerformances.Get(note) ?? new NotePerformance()) with { Velocity = 101, OffsetTicks = 20 });
        });
        Assert.Equal(20, rig.NoteList().Single().Start);

        rig.Apply(rig.Click(Quarter, A3));

        var halves = rig.NoteList();
        Assert.Equal(2, halves.Count);
        Assert.All(halves, half => Assert.Equal(101, half.Velocity));
        Assert.All(halves, half => Assert.True(half.IsPalmMute));
        Assert.Equal(20, halves[0].Start);
        Assert.Equal(0, halves[0].WrittenStart);
        Assert.Equal(Quarter, halves[1].Start);
    }

    // ----- Cut: drums and undo -----

    [Fact]
    public void Cut_OnADrumStaff_DoesNothing_AndShowsTheForbiddenPointer()
    {
        var rig = new Rig(Drums, RollTool.Cut, isDrums: true);

        Assert.Null(rig.Click(0, Kick));

        rig.Gestures.Move(rig.X(0), rig.Y(Kick), RollModifiers.None);
        Assert.Equal(RollPointer.Forbidden, rig.Gestures.Feedback.Pointer);
    }

    [Fact]
    public void Cut_IsOneUndoStepThatRestoresTheExactSong()
    {
        var rig = new Rig(ThreeWholeNotes, RollTool.Cut);
        var edit = Assert.IsType<RollEdit>(rig.Stroke(RollModifiers.None, (Quarter, 53), (Quarter, 47)));

        EditTestHelper.AssertUndoRestoresBytes(rig.Screen.Score, edit.Command);
    }

    [Fact]
    public void Cut_Pointer_IsTheCutPointerOnANote_EvenWithCtrlHeld()
    {
        var rig = new Rig(HalfNote, RollTool.Cut);

        rig.Gestures.Move(rig.X(Quarter), rig.Y(A3), RollModifiers.Ctrl);

        Assert.Equal(RollPointer.Cut, rig.Gestures.Feedback.Pointer);
    }

    // ----- Brush (FR-B11) -----

    [Fact]
    public void Brush_DragAlongARow_PaintsOneNoteOfTheGridStepForEachCellItCrosses()
    {
        var rig = new Rig(Empty, RollTool.Brush);

        var edit = rig.Apply(rig.Stroke(RollModifiers.None, (100, A3), (800, A3), (1500, A3)));

        Assert.Equal("0+480:48 480+480:48 960+480:48 1440+480:48", rig.Notes());
        Assert.Equal("Paint notes", edit.Command.Description);
    }

    [Fact]
    public void Brush_AClickPaintsTheCellUnderThePointer()
    {
        var rig = new Rig(Empty, RollTool.Brush);

        var edit = rig.Apply(rig.Click(1000, A3));

        Assert.Equal("960+480:48", rig.Notes());
        Assert.Equal("Add note", edit.Command.Description);
    }

    [Fact]
    public void Brush_DragAcrossRows_PaintsACellOnEveryRowAndCellThePathCrosses()
    {
        var rig = new Rig(Empty, RollTool.Brush);

        rig.Apply(rig.Stroke(RollModifiers.None, (0, A3), (1440, D4)));

        var notes = rig.NoteList();
        Assert.Equal([A3, A3 + 1, D4], notes.Select(note => note.Pitch).Distinct().OrderBy(pitch => pitch));
        Assert.Equal(A3, notes[0].Pitch);
        Assert.Equal(D4, notes[^1].Pitch);
        Assert.All(notes, note => Assert.Equal(Eighth, note.SoundTicks));
        Assert.All(notes, note => Assert.Equal(0, note.Start % Eighth));
        Assert.Equal(notes.Count, notes.Select(note => (note.Start, note.Pitch)).Distinct().Count());
    }

    [Fact]
    public void Brush_AStrokeThatTurnsBackOverItsOwnCells_NeitherDoublesNorLosesThem()
    {
        var rig = new Rig(Empty, RollTool.Brush);

        rig.Apply(rig.Stroke(RollModifiers.None, (0, A3), (1440, A3), (480, A3)));

        Assert.Equal("0+480:48 480+480:48 960+480:48 1440+480:48", rig.Notes());
    }

    [Fact]
    public void Brush_AStrokeThatTurnsBackOnAnotherRow_StartsNewNotesAndKeepsTheFirstLegsNotes()
    {
        var rig = new Rig(Empty, RollTool.Brush);

        var edit = rig.Apply(rig.Stroke(RollModifiers.None, (0, A3), (1440, A3), (1440, D4), (0, D4)));

        string firstLeg = "0+480:48 480+480:48 960+480:48 1440+480:48";
        string secondLeg = "0+480:50 480+480:50 960+480:50 1440+480:50";
        Assert.Equal(8, rig.NoteList().Count(note => note.Pitch is A3 or D4));
        Assert.Contains(firstLeg, string.Join(" ", rig.NoteList().Where(note => note.Pitch == A3).Select(note => $"{note.Start}+{note.SoundTicks}:{note.Pitch}")));
        Assert.Contains(secondLeg, string.Join(" ", rig.NoteList().Where(note => note.Pitch == D4).Select(note => $"{note.Start}+{note.SoundTicks}:{note.Pitch}")));
        Assert.Equal("Paint notes", edit.Command.Description);
    }

    [Fact]
    public void Brush_SkipsCellsThatAlreadyHoldANoteOfThatPitch()
    {
        var rig = new Rig(NoteAtQuarter, RollTool.Brush);

        rig.Apply(rig.Stroke(RollModifiers.None, (0, A3), (1920, A3)));

        Assert.Equal($"0+{Eighth}:48 {Eighth}+{Eighth}:48 {Quarter}+{Quarter}:48 1920+{Eighth}:48", rig.Notes());
    }

    [Fact]
    public void Brush_AFullyCoveredStroke_GivesNoEdit()
    {
        var rig = new Rig(NoteAtQuarter, RollTool.Brush);

        Assert.Null(rig.Click(1100, A3));
        Assert.Null(rig.Stroke(RollModifiers.None, (Quarter, A3), (1700, A3)));
    }

    [Fact]
    public void Brush_NeverPaintsPastTheSongEnd()
    {
        var rig = new Rig(OneBar, RollTool.Brush);

        rig.Apply(rig.Stroke(RollModifiers.None, (3400, A3), (4400, A3)));

        Assert.Equal($"3360+{Eighth}:48", rig.Notes());
    }

    [Fact]
    public void Brush_ShowsTheNotesItWillPaintAsGhosts_AndTheBrushPointer()
    {
        var rig = new Rig(Empty, RollTool.Brush);

        rig.Gestures.Press(rig.X(0), rig.Y(A3), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(rig.X(1000), rig.Y(A3), RollModifiers.None);

        Assert.Equal(
            [new RollGhost(0, Eighth, A3, false), new RollGhost(Eighth, Eighth, A3, false), new RollGhost(Quarter, Eighth, A3, false)],
            rig.Gestures.Feedback.Ghosts);
        Assert.Equal(RollPointer.Brush, rig.Gestures.Feedback.Pointer);
        Assert.Equal([A3], rig.Gestures.Feedback.PitchesToHear);
    }

    [Fact]
    public void Brush_IsOneUndoStepThatRestoresTheExactSong()
    {
        var rig = new Rig(NoteAtQuarter, RollTool.Brush);
        var edit = Assert.IsType<RollEdit>(rig.Stroke(RollModifiers.None, (0, A3), (1920, A3), (1920, D4)));

        EditTestHelper.AssertUndoRestoresBytes(rig.Screen.Score, edit.Command);
    }

    [Fact]
    public void Brush_CtrlDragBoxSelectsAsInEveryTool()
    {
        var rig = new Rig(Empty, RollTool.Brush);

        Assert.IsType<RollSelect>(rig.Stroke(RollModifiers.Ctrl, (0, A3), (1000, 52)));
    }

    [Fact]
    public void Brush_Cancel_PaintsNothing()
    {
        var rig = new Rig(Empty, RollTool.Brush);

        rig.Gestures.Press(rig.X(0), rig.Y(A3), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(rig.X(1000), rig.Y(A3), RollModifiers.None);
        rig.Gestures.Cancel();
        Assert.Null(rig.Gestures.Finished);
        Assert.Equal("", rig.Notes());
    }

    // ----- Brush on drums (FR-B11: greyed out) -----

    [Fact]
    public void Brush_OnADrumStaff_IsForbidden_AndMakesNoEdit()
    {
        var rig = new Rig(Drums, RollTool.Brush, isDrums: true);

        Assert.Null(rig.Click(480, Kick));
        Assert.Null(rig.Stroke(RollModifiers.None, (0, Kick), (1500, Kick)));
        Assert.Null(rig.Stroke(RollModifiers.None, (1920, Kick), (1920, Crash)));

        rig.Gestures.Move(rig.X(480), rig.Y(Kick), RollModifiers.None);
        Assert.Equal(RollPointer.Forbidden, rig.Gestures.Feedback.Pointer);
        Assert.Equal("0:36 960:38 1920:42 2880:49", string.Join(" ", rig.NoteList().Select(note => $"{note.Start}:{note.Pitch}")));
    }

    // ----- A chord keeps its other notes held (FR-B35 and the voice rule) -----

    [Fact]
    public void Cut_OneNoteOfAChord_LeavesTheOtherNotesSoundingToTheirOwnEnd_AsTiedPieces()
    {
        var rig = new Rig(ChordNote, RollTool.Cut);
        var edit = Assert.IsType<RollEdit>(rig.Click(Quarter, A3));
        EditTestHelper.AssertUndoRestoresBytes(rig.Screen.Score, edit.Command);

        rig.Apply(edit);

        Assert.Equal($"0+{Quarter}:48 0+1920:55 {Quarter}+{Quarter}:48", rig.Notes());
    }

    [Fact]
    public void SplitAtGrid_OnOneNoteOfAChord_LeavesTheOtherNoteHeld()
    {
        var rig = new Rig(ChordNote, RollTool.Cut);
        var selection = new List<SelectedItem> { rig.NoteList().Single(note => note.Pitch == A3).Item };
        var result = RollOperations.SplitAtGrid(rig.Screen.Score, rig.Model, selection, Quarter);
        Assert.False(result.IsRefused, result.Refusal);
        EditTestHelper.AssertUndoRestoresBytes(rig.Screen.Score, result.Command!);

        Assert.True(rig.Screen.Apply(result.Command!).Success);
        rig.Reload();

        Assert.Equal($"0+{Quarter}:48 0+1920:55 {Quarter}+{Quarter}:48", rig.Notes());
    }
    // ----- The keys held when the button is let go, with no move in between (R9-K05-003) -----

    [Theory]
    [InlineData(RollModifiers.None, RollModifiers.Ctrl, "0+960:48")]
    [InlineData(RollModifiers.None, RollModifiers.Shift, "960+960:48")]
    [InlineData(RollModifiers.Ctrl, RollModifiers.None, "0+960:48 960+960:48")]
    public void Cut_TheKeysOfTheReleaseCount_AlsoWithoutAMove(RollModifiers atThePress, RollModifiers atTheRelease, string notes)
    {
        var rig = new Rig(HalfNote, RollTool.Cut);

        rig.Gestures.Press(rig.X(1000), rig.Y(A3), RollButton.Left, atThePress, 1);
        rig.Gestures.Release(rig.X(1000), rig.Y(A3), atTheRelease);
        rig.Apply(rig.Gestures.Finished);

        Assert.Equal(notes, rig.Notes());
    }

    [Theory]
    [InlineData(RollModifiers.None, RollModifiers.Shift, "Copy notes")]
    [InlineData(RollModifiers.Shift, RollModifiers.None, "Move notes")]
    [InlineData(RollModifiers.Shift, RollModifiers.Shift, "Copy notes")]
    [InlineData(RollModifiers.None, RollModifiers.None, "Move notes")]
    public void Move_ShiftAtTheReleaseDecidesBetweenMoveAndCopy(RollModifiers atTheMove, RollModifiers atTheRelease, string description)
    {
        var rig = new Rig(HalfNote, RollTool.Select);

        rig.Gestures.Press(rig.X(960), rig.Y(A3), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(rig.X(2880), rig.Y(A3), atTheMove);
        rig.Gestures.Release(rig.X(2880), rig.Y(A3), atTheRelease);

        Assert.Equal(description, Assert.IsType<RollEdit>(rig.Gestures.Finished).Command.Description);
    }

}
