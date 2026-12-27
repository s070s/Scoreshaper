using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using SkiaSharp;
using static GuitarProWizard.Tests.Editing.VelocityTestSong;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollVelocityLaneTests
{
    /// <summary>Four quarter notes (E2, F#2, G2, E2) on a long first bar, then an empty bar.</summary>
    private const string FourNotes = "\\title \"T\" . :4 0.6 2.6 3.6 0.6 | r r r r |";

    /// <summary>A chord of two notes, then three single notes.</summary>
    private const string ChordFirst = "\\title \"T\" . :4 (0.6 0.5) 3.6 5.6 0.6 | r r r r |";

    private const int PointerSteps = 4;

    private sealed class Rig
    {
        public Rig(string alphaTex, params int[] offsets)
        {
            Score = TestSongs.FromAlphaTex(alphaTex);
            foreach (var (note, offset) in ScoreFacts.AllNotes(Score).Zip(offsets))
            {
                NotePerformances.Set(note, new NotePerformance(OffsetTicks: offset));
            }

            Model = RollModel.Build(Score, 0, 0);
            View = new RollViewport { Width = 848, Height = 424, LaneHeight = RollLane.DefaultHeight };
            View.FitTo(Enumerable.Range(0, Model.Time.BarCount).SelectMany(Model.NotesInBar), Model.Time);
            Gestures = new RollLaneGestures(Model, View);
        }

        public Score Score { get; }

        public RollModel Model { get; }

        public RollViewport View { get; }

        public RollLaneGestures Gestures { get; }

        public IReadOnlyList<LaneStem> Stems => RollLane.Stems(Model, View);

        public double Y(int velocity) => RollLane.YOf(View, velocity);

        /// <summary>Press at (x, y), move through a few points to the end, release; returns what the gesture finished with.</summary>
        public RollVelocityEdit? Drag(double fromX, double fromY, double toX, double toY, RollModifiers modifiers = RollModifiers.None)
        {
            Gestures.Press(fromX, fromY, RollButton.Left, modifiers);
            for (int step = 1; step <= PointerSteps; step++)
            {
                double share = step / (double)PointerSteps;
                Gestures.Move(fromX + ((toX - fromX) * share), fromY + ((toY - fromY) * share), modifiers);
            }

            Gestures.Release(toX, toY);
            return Gestures.Finished;
        }

        public EditResult Apply(RollVelocityEdit edit)
        {
            var result = edit.Command.Apply(Score);
            Model.RebuildBars(Score, result.ChangedBars);
            return result;
        }

        public int[] Velocities() => [.. Enumerable.Range(0, Model.Time.BarCount).SelectMany(Model.NotesInBar).Select(note => note.Velocity)];
    }

    private static int[] Exact(Score score) => [.. ScoreFacts.AllNotes(score).Take(4).Select(NoteFilter.VelocityOf)];

    [Fact]
    public void ValueAndY_RoundTripForEveryVelocity_AndStayInsideTheLane()
    {
        var rig = new Rig(FourNotes);

        for (int velocity = 1; velocity <= 127; velocity++)
        {
            Assert.Equal(velocity, RollLane.ValueAt(rig.View, rig.Y(velocity)));
        }

        Assert.Equal(RollLane.ContentTop(rig.View), rig.Y(127), 6);
        Assert.Equal(RollLane.ContentBottom(rig.View), rig.Y(1), 6);
        Assert.Equal(rig.View.LaneTop + RollHitTest.SplitterHeight + 2, RollLane.ContentTop(rig.View), 6);
        Assert.Equal(rig.View.Height - 2, RollLane.ContentBottom(rig.View), 6);
        Assert.Equal(127, RollLane.ValueAt(rig.View, rig.View.LaneTop - 50));
        Assert.Equal(1, RollLane.ValueAt(rig.View, rig.View.Height + 50));
        Assert.Equal(RollLane.MinHeight, RollLane.ClampHeight(5));
        Assert.Equal(RollLane.MaxHeight, RollLane.ClampHeight(900));
        Assert.Equal(120, RollLane.DefaultHeight);
    }

    [Fact]
    public void StemAt_PicksTheNearestStemWithinFourPixels_AndAChordIsSpreadSideBySide()
    {
        var rig = new Rig(ChordFirst);
        var stems = rig.Stems;

        Assert.Equal(5, stems.Count);
        Assert.Equal(RollLane.ChordSpread, stems[1].X - stems[0].X, 6);
        Assert.Equal(40, stems[0].Note.Pitch);
        Assert.True(stems[1].Note.Pitch > stems[0].Note.Pitch);
        Assert.Same(stems[0].Note, RollLane.StemAt(stems, stems[0].X + 1)!.Note);
        Assert.Same(stems[1].Note, RollLane.StemAt(stems, stems[1].X + 1)!.Note);
        Assert.Same(stems[2].Note, RollLane.StemAt(stems, stems[2].X - 4)!.Note);
        Assert.Null(RollLane.StemAt(stems, stems[2].X + 4.5));
    }

    [Fact]
    public void DragAStem_SetsTheExactVelocityInOneUndoStep_ThatRestoresExactly()
    {
        var rig = new Rig(FourNotes);
        var stem = rig.Stems[1];
        var before = Exact(rig.Score);

        var edit = rig.Drag(stem.X, rig.Y(95), stem.X, rig.Y(40));

        Assert.NotNull(edit);
        Assert.True(rig.Apply(edit).Success);
        Assert.Equal(40, NotePerformances.Get(ScoreFacts.AllNotes(rig.Score).ElementAt(1))!.Velocity);
        Assert.Equal([before[0], 40, before[2], before[3]], Exact(rig.Score));
        Assert.Equal(40, rig.Velocities()[1]);

        edit.Command.Undo(rig.Score);

        Assert.Equal(before, Exact(rig.Score));
        Assert.DoesNotContain(ScoreFacts.AllNotes(rig.Score), NotePerformances.Has);
    }

    [Fact]
    public void DragAStem_ShowsTheValueWhileDragging_AndCancelDoesNothing()
    {
        var rig = new Rig(FourNotes);
        var stem = rig.Stems[0];

        rig.Gestures.Press(stem.X, rig.Y(95), RollButton.Left, RollModifiers.None);
        rig.Gestures.Move(stem.X, rig.Y(70), RollModifiers.None);

        Assert.Equal("Velocity 70", rig.Gestures.Feedback.Status);
        Assert.Equal(70, Assert.Single(rig.Gestures.Feedback.Preview).Velocity);

        rig.Gestures.Cancel();

        Assert.Null(rig.Gestures.Finished);
        Assert.False(rig.Gestures.IsActive);
        Assert.DoesNotContain(ScoreFacts.AllNotes(rig.Score), NotePerformances.Has);
    }

    [Fact]
    public void ClickWithoutMoving_ChangesNothing()
    {
        var rig = new Rig(FourNotes);
        var stem = rig.Stems[0];

        var edit = rig.Drag(stem.X, rig.Y(50), stem.X, rig.Y(50));

        Assert.Null(edit);
    }

    [Fact]
    public void DrawALine_SetsEveryCrossedNoteToTheLinesValueAtItsX_InOneStep()
    {
        var rig = new Rig(FourNotes);
        var stems = rig.Stems;
        double fromX = stems[0].X - 10;
        double toX = stems[3].X + 10;

        // Drawn from right to left: the left end is on the lane's name, where a press starts nothing.
        var edit = rig.Drag(toX, rig.Y(110), fromX, rig.Y(20));

        Assert.NotNull(edit);
        Assert.Equal("Set velocities", edit.Command.Description);
        Assert.True(rig.Apply(edit).Success);
        int[] expected = [.. stems.Select(stem => (int)Math.Round(20 + (90 * (stem.X - fromX) / (toX - fromX)), MidpointRounding.AwayFromZero))];
        Assert.Equal(expected, Exact(rig.Score));
        Assert.True(expected[0] < expected[1] && expected[1] < expected[2] && expected[2] < expected[3]);

        edit.Command.Undo(rig.Score);
        Assert.DoesNotContain(ScoreFacts.AllNotes(rig.Score), NotePerformances.Has);
    }

    [Fact]
    public void DrawALine_OnlyTouchesTheStemsItCrosses()
    {
        var rig = new Rig(FourNotes);
        var stems = rig.Stems;

        var edit = rig.Drag(stems[1].X - 5, rig.Y(30), stems[2].X + 5, rig.Y(30));

        Assert.NotNull(edit);
        var before = Exact(TestSongs.FromAlphaTex(FourNotes));
        Assert.True(rig.Apply(edit).Success);
        Assert.Equal([before[0], 30, 30, before[3]], Exact(rig.Score));
    }

    [Fact]
    public void TheStemOfAGhostNote_ShowsWhatItPlays_AndADragStartsThere()
    {
        var rig = new Rig("\\title \"T\" . :4 3.6{g} r r r |");
        var stem = rig.Stems[0];

        var edit = rig.Drag(stem.X, rig.Y(79), stem.X, rig.Y(79) - 20, RollModifiers.Shift);

        Assert.Equal(79, stem.Note.Velocity);
        Assert.NotNull(edit);
        Assert.True(rig.Apply(edit).Success);
        Assert.Equal(84, Exact(rig.Score)[0]);
    }

    [Fact]
    public void FineDrag_WithShift_ChangesOneStepPerFourPixels()
    {
        var rig = new Rig(FourNotes);
        var stem = rig.Stems[2];
        int start = stem.Note.Velocity;

        var edit = rig.Drag(stem.X, rig.Y(start), stem.X, rig.Y(start) - 20, RollModifiers.Shift);

        Assert.NotNull(edit);
        Assert.True(rig.Apply(edit).Success);
        Assert.Equal(start + 5, Exact(rig.Score)[2]);
    }

    [Fact]
    public void AltDrag_SetsEveryCrossedNoteToThePressedValue()
    {
        var rig = new Rig(FourNotes);
        var stems = rig.Stems;

        var edit = rig.Drag(stems[0].X, rig.Y(33), stems[2].X, rig.Y(120), RollModifiers.Alt);

        Assert.NotNull(edit);
        Assert.True(rig.Apply(edit).Success);
        Assert.Equal([33, 33, 33], Exact(rig.Score).Take(3));
        Assert.NotEqual(33, Exact(rig.Score)[3]);
    }

    [Fact]
    public void AltClickOnASelectedNoteOfSeveral_SetsOneValueOnAllSelectedNotes()
    {
        var rig = new Rig(FourNotes);
        var stems = rig.Stems;
        rig.Gestures.Selection = new HashSet<SelectedItem> { stems[0].Note.Item, stems[2].Note.Item, stems[3].Note.Item };

        var edit = rig.Drag(stems[2].X, rig.Y(70), stems[2].X, rig.Y(70), RollModifiers.Alt);

        Assert.NotNull(edit);
        Assert.True(rig.Apply(edit).Success);
        int unselected = stems[1].Note.Velocity;
        Assert.Equal([70, unselected, 70, 70], Exact(rig.Score));
    }

    [Fact]
    public void DragASelectedStem_MovesAllSelectedNotesByTheSameAmount()
    {
        var rig = new Rig(FourNotes);
        var stems = rig.Stems;
        rig.Gestures.Selection = new HashSet<SelectedItem> { stems[0].Note.Item, stems[1].Note.Item };
        int start = stems[0].Note.Velocity;

        var edit = rig.Drag(stems[0].X, rig.Y(start), stems[0].X, rig.Y(start - 30));

        Assert.NotNull(edit);
        Assert.True(rig.Apply(edit).Success);
        Assert.Equal([start - 30, start - 30], Exact(rig.Score).Take(2));
        Assert.Equal(start, Exact(rig.Score)[2]);
    }

    [Fact]
    public void Hover_ShowsTheExactValueOfTheStemUnderThePointer()
    {
        var rig = new Rig(FourNotes);
        var stem = rig.Stems[1];

        rig.Gestures.Move(stem.X + 2, rig.Y(10), RollModifiers.None);
        Assert.Equal($"Velocity {stem.Note.Velocity}", rig.Gestures.Feedback.Status);

        rig.Gestures.Move(stem.X + 20, rig.Y(10), RollModifiers.None);
        Assert.Equal("", rig.Gestures.Feedback.Status);
    }

    [Fact]
    public void PressOutsideTheLane_OrOnTheSplitter_DoesNotStartAGesture()
    {
        var rig = new Rig(FourNotes);
        var stem = rig.Stems[0];

        rig.Gestures.Press(stem.X, rig.View.LaneTop + 1, RollButton.Left, RollModifiers.None);
        Assert.False(rig.Gestures.IsActive);

        rig.Gestures.Press(stem.X, rig.View.LaneTop - 30, RollButton.Left, RollModifiers.None);
        Assert.False(rig.Gestures.IsActive);

        rig.Gestures.Press(stem.X, rig.Y(50), RollButton.Right, RollModifiers.None);
        Assert.False(rig.Gestures.IsActive);
    }

    [Fact]
    public void TypedVelocity_GivesEverySelectedNoteTheNumber_AndRefusesZeroAnd128()
    {
        var rig = new Rig(FourNotes);
        var selection = rig.Stems.Take(2).Select(stem => stem.Note.Item).ToList();

        Assert.Equal("", RollLane.TypedVelocity(selection, 77, out var command));
        Assert.True(command!.Apply(rig.Score).Success);
        Assert.Equal([77, 77], Exact(rig.Score).Take(2));
        command.Undo(rig.Score);
        Assert.DoesNotContain(ScoreFacts.AllNotes(rig.Score), NotePerformances.Has);

        Assert.Equal("", RollLane.TypedVelocity(selection, 1, out _));
        Assert.Equal("", RollLane.TypedVelocity(selection, 127, out _));
        Assert.Equal("Velocity goes from 1 (softest) to 127 (loudest).", RollLane.TypedVelocity(selection, 0, out var zero));
        Assert.Null(zero);
        Assert.Equal("Velocity goes from 1 (softest) to 127 (loudest).", RollLane.TypedVelocity(selection, 128, out var tooLoud));
        Assert.Null(tooLoud);
        Assert.Equal("Nothing is selected.", RollLane.TypedVelocity([], 50, out _));
    }

    [Fact]
    public void Saving_GuitarProRoundsTypedVelocitiesToTheNearestDynamicsWithOneWarning_AndMidiKeepsThemExact()
    {
        using var folder = new TempFolder("velocity-lane");
        var score = Make();
        Assert.Equal("", RollLane.TypedVelocity(FirstBar(), 90, out var command));
        Assert.True(command!.Apply(score).Success);

        Assert.Equal("", SaveAs(score, Path.Combine(folder.Path, "song.mid"), out string midiWarning));
        Assert.Equal("", midiWarning);
        Assert.Equal([90, 90, 90, 90], MidiVelocities(Path.Combine(folder.Path, "song.mid")).Take(4));

        Assert.Equal("", SaveAs(score, Path.Combine(folder.Path, "song.gp"), out string warning));
        Assert.Contains("velocity became dynamics (4 notes)", warning, StringComparison.Ordinal);
        Assert.Equal([DynamicValue.F, DynamicValue.F, DynamicValue.F, DynamicValue.F], ReopenedDynamics(Path.Combine(folder.Path, "song.gp")));
        Assert.Equal([90, 90, 90, 90], Velocities(score));
    }

    [Fact]
    public void DynamicsMarks_LeaveOutRests()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 {dy mf} r 2.6 {dy mf} r | r r r r |");
        // As an old Guitar Pro file is read: a rest keeps the default f.
        foreach (var rest in score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Where(beat => beat.IsRest))
        {
            rest.Dynamics = DynamicValue.F;
        }

        var marks = RollDynamicsMark.From(score, RollModel.Build(score, 0, 0));

        Assert.Equal([(0L, 79)], marks.Select(mark => (mark.Tick, mark.Velocity)));
    }

    [Fact]
    public void DynamicsMarks_AreReadWhereTheWrittenDynamicsChange()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 {dy pp} 2.6 3.6 {dy ff} 0.6 | r r r r |");
        var model = RollModel.Build(score, 0, 0);

        var marks = RollDynamicsMark.From(score, model);

        Assert.Equal([(0L, 31), (1920L, 111)], marks.Select(mark => (mark.Tick, mark.Velocity)));
    }

    [Fact]
    public void Paint_DrawsAStemPerNote_DarkerWhenLouder_InTheSelectionColourWhenSelected_AndTheSeparator()
    {
        var rig = new Rig(FourNotes);
        var colours = RollColours.Light;
        var stems = rig.Stems;
        RollPaintInput Input(IEnumerable<SelectedItem>? selected = null, IReadOnlyList<(SelectedItem, int)>? preview = null) =>
            new(rig.Model, rig.View, colours, new HashSet<SelectedItem>(selected ?? []), 0, RollRulerMarks.None, LanePreview: preview);

        SKColor StemPixel(SKBitmap bitmap, int index, int velocity) =>
            bitmap.GetPixel((int)stems[index].X, (int)((rig.Y(velocity) + RollLane.ContentBottom(rig.View)) / 2));

        using var plain = RollPainter.Render(Input());
        var stemPixel = StemPixel(plain, 1, stems[1].Note.Velocity);
        Assert.True(stemPixel.Blue > stemPixel.Red + 30, $"Expected a bluish stem, got {stemPixel}.");
        var emptyBetween = plain.GetPixel((int)((stems[1].X + stems[2].X) / 2), (int)RollLane.ContentBottom(rig.View) - 4);
        Assert.Equal(colours.Sheet, emptyBetween);

        var separator = plain.GetPixel((int)rig.View.Width - 4, (int)rig.View.LaneTop);
        Assert.NotEqual(colours.Sheet, separator);

        using var quietLoud = RollPainter.Render(Input(preview: [(stems[1].Note.Item, 20), (stems[2].Note.Item, 127)]));
        var quiet = StemPixel(quietLoud, 1, 20);
        var loud = StemPixel(quietLoud, 2, 127);
        Assert.True(loud.Red + loud.Green + loud.Blue < quiet.Red + quiet.Green + quiet.Blue, $"Loud {loud} should be darker than quiet {quiet}.");

        using var selected = RollPainter.Render(Input([stems[1].Note.Item]));
        Assert.Equal(colours.Selected, StemPixel(selected, 1, stems[1].Note.Velocity));
    }

    [Fact]
    public void AChordThatSoundsAFewTicksApart_HasBarsAtLeastThreePixelsApart_AndADragOnOneChangesOnlyIt()
    {
        var rig = new Rig("\\title \"T\" . :4 r (0.6 2.5 2.4) r r |", 5, -8, 12);
        var stems = rig.Stems;

        Assert.Equal(3, stems.Count);
        Assert.All(stems.Zip(stems.Skip(1)), pair => Assert.True(pair.Second.X - pair.First.X >= RollLane.ChordSpread - 0.001));

        var before = rig.Velocities();
        var edit = rig.Drag(stems[1].X, rig.Y(stems[1].Note.Velocity), stems[1].X, rig.Y(30));
        rig.Apply(edit!);
        Assert.Equal(1, before.Zip(rig.Velocities()).Count(pair => pair.First != pair.Second));
    }

    [Theory]
    [InlineData("\\title \"T\" . :4 r (0.6 2.5 2.4) r r |", 0, 150, 300)]
    [InlineData("\\title \"T\" . :4 r 3.6{gr} (0.6 2.5) r r |", 0, 0, 0)]
    [InlineData("\\title \"T\" . :8 0.6{tu 3} 2.6{tu 3} 3.6{tu 3} :4 r r r |", 0, 0, 0)]
    public void StrumGraceAndTripletNotes_HaveTheirBarsAtTheirOwnPlaces(string alphaTex, int first, int second, int third)
    {
        var rig = new Rig(alphaTex, first, second, third);
        rig.View.BeatWidth = 240;

        Assert.All(rig.Stems.GroupBy(stem => stem.Note.Start).Select(group => group.First()), stem => Assert.Equal(rig.View.XOf(stem.Note.Start), stem.X, 6));
    }

    [Fact]
    public void ANoteHiddenUnderTheLanesName_IsNotHoveredPressedOrDrawnOver()
    {
        var rig = new Rig(FourNotes);
        rig.View.BeatWidth = 96;
        // The first note starts 16 pixels left of the grid: still in the painter's list, but hidden.
        rig.View.ScrollTick = 160;
        double hidden = rig.View.XOf(0);
        var before = rig.Velocities();

        rig.Gestures.Move(hidden, rig.Y(60), RollModifiers.None);
        Assert.Equal("", rig.Gestures.Feedback.Status);
        rig.Gestures.Press(hidden, rig.Y(60), RollButton.Left, RollModifiers.None);
        Assert.False(rig.Gestures.IsActive);

        var edit = rig.Drag(rig.View.XOf(2 * 960) + 8, rig.Y(40), 0, rig.Y(40));
        Assert.NotNull(edit);
        rig.Apply(edit);

        var after = rig.Velocities();
        Assert.Equal(before[0], after[0]);
        Assert.NotEqual(before[1], after[1]);
    }
}
