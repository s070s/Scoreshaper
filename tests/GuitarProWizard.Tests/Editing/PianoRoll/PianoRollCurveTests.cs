using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>Pitch curves in the roll (SS-PR-S2-06): reading and showing them (FR-F01, F09, F14, G14, G15, Q11) and editing their points with the Point tool (FR-B07, F02, F03, F10, F12, C25).</summary>
public class PianoRollCurveTests
{
    private const int Quarter = 960;
    private const int Semitone = RollCurves.SemitoneWheel;
    private const int QuarterTone = RollCurves.QuarterToneWheel;

    /// <summary>A Guitar Pro bend position runs 0 to 60 along the note; a bend value counts quarter tones (4 = a whole tone).</summary>
    private const int WholeNotePosition = 60;

    private const int FullBend = 4;
    private const int Close = 40;

    private const string Header = "\\title \"T\" . ";
    private const string OneNote = Header + ":4 3.5 r r r | r.1 |";
    private const string Drums = Header + "\\track \"Drums\" \\instrument percussion :4 36 r r r |";

    /// <summary>The roll model and view of the song's first staff: 96 pixels for a quarter, rows 14 pixels tall, the first note's row in view.</summary>
    private sealed class Rig
    {
        public Rig(string alphaTex, Action<Note>? prepare = null)
        {
            Score = TestSongs.FromAlphaTex(alphaTex);
            if (prepare is not null)
            {
                prepare(ScoreFacts.AllNotes(Score).First());
            }

            Model = RollModel.Build(Score, 0, 0);
            View = new RollViewport { Width = 900, Height = 400 };
            View.SetSong(Model.Time);
            View.BeatWidth = 96;
            View.RowHeight = 14;
            View.TopPitch = 70;
        }

        public Score Score { get; }

        public RollModel Model { get; }

        public RollViewport View { get; }

        public RollNote Note => Model.NotesInBar(0)[0];

        public SKBitmap Render(IReadOnlySet<SelectedItem>? selected = null) =>
            RollPainter.Render(new RollPaintInput(Model, View, RollColours.Light, selected ?? new HashSet<SelectedItem>(), 0, RollRulerMarks.None));
    }

    private static Action<Note> Bend(params (int Position, int Value)[] points) =>
        note => note.BendPoints = [.. points.Select(point => new BendPoint(point.Position, point.Value))];

    private static List<(int Tick, int Value)> TicksAndValues(RollCurve curve) => [.. curve.Points.Select(point => (point.Tick, point.Value))];

    private static bool IsNear(SKColor first, SKColor second) =>
        Math.Abs(first.Red - second.Red) + Math.Abs(first.Green - second.Green) + Math.Abs(first.Blue - second.Blue) < Close;

    /// <summary>True when a pixel within one pixel of the place has the colour (a line one and a half pixels wide does not always cover the pixel whose corner it crosses).</summary>
    private static bool HasColourNear(SKBitmap bitmap, int x, int y, SKColor colour) =>
        Enumerable.Range(x - 1, 3).Any(px => Enumerable.Range(y - 1, 3).Any(py => IsNear(bitmap.GetPixel(px, py), colour)));

    // ----- Reading the curve (FR-F01, FR-Q11, FR-G14, FR-G15) -----

    [Fact]
    public void Curve_OfANoteWithoutBendOrVibrato_IsNone()
    {
        var rig = new Rig(OneNote);

        Assert.Null(rig.Note.Curve);
    }

    [Fact]
    public void Curve_OfAGuitarProBend_IsReadFromItsBendPointsAlongTheNote()
    {
        var rig = new Rig(OneNote, Bend((0, 0), (30, FullBend), (WholeNotePosition, FullBend)));

        var curve = rig.Note.Curve!;

        Assert.Equal(RollCurveSource.Bend, curve.Source);
        Assert.Equal([(0, 0), (Quarter / 2, 2 * Semitone), (Quarter, 2 * Semitone)], TicksAndValues(curve));
        Assert.True(curve.HasPoints);
    }

    [Theory]
    [InlineData("0:0,60:4", RollCurveKind.Bend, "Bend")]
    [InlineData("0:0,30:4,60:2", RollCurveKind.BendRelease, "Bend and release")]
    [InlineData("0:4,60:4", RollCurveKind.PreBend, "Pre-bend")]
    [InlineData("0:4,60:0", RollCurveKind.Release, "Release")]
    [InlineData("0:4,30:4,60:2", RollCurveKind.PreBendRelease, "Pre-bend and release")]
    public void Curve_NamesBendReleaseAndPreBendTypes(string points, RollCurveKind kind, string words)
    {
        var pairs = points.Split(',').Select(text => text.Split(':')).Select(parts => (int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture))).ToArray();
        var rig = new Rig(OneNote, Bend(pairs));

        Assert.Equal(kind, rig.Note.Curve!.Kind);
        Assert.Equal(words, rig.Note.Curve.KindText);
    }

    [Fact]
    public void Curve_OfTheExactWheel_WinsOverTheGuitarProBend()
    {
        var wheel = new PitchWheelPoint[] { new(0, 0), new(480, Semitone) };
        var rig = new Rig(OneNote, note =>
        {
            Bend((0, 0), (WholeNotePosition, FullBend))(note);
            NotePerformances.Set(note, new NotePerformance(PitchWheel: wheel));
        });

        Assert.Equal(RollCurveSource.Wheel, rig.Note.Curve!.Source);
        Assert.Equal([(0, 0), (480, Semitone)], TicksAndValues(rig.Note.Curve));
    }

    [Fact]
    public void Curve_OfAVibratoMark_IsAWaveAroundTheNote_WiderForWideVibrato_AndHasNoPointsToPick()
    {
        var slight = new Rig(OneNote, note => note.Vibrato = VibratoType.Slight).Note.Curve!;
        var wide = new Rig(OneNote, note => note.Vibrato = VibratoType.Wide).Note.Curve!;

        Assert.Equal(RollCurveKind.Vibrato, slight.Kind);
        Assert.Equal(RollCurveSource.Vibrato, slight.Source);
        Assert.False(slight.HasPoints);
        Assert.Contains(slight.Points, point => point.Value > 0);
        Assert.Contains(slight.Points, point => point.Value < 0);
        Assert.True(wide.Points.Max(point => point.Value) > slight.Points.Max(point => point.Value));
    }

    private const string HeldBendAndRelease = Header + ":4 3.5{b (0 4)} -.5{b (4 0)} r r | r.1 |";

    [Fact]
    public void Curve_OfAHeldNoteWithATiedRelease_HasBoth_AndTheWordsBendAndRelease()
    {
        var note = new Rig(HeldBendAndRelease).Note;

        var curve = note.Curve!;

        Assert.Equal("Bend and release", curve.KindText);
        Assert.Equal((0, 0), TicksAndValues(curve)[0]);
        Assert.Equal((2 * Quarter, 0), TicksAndValues(curve)[^1]);
        Assert.Equal(2 * Semitone, curve.Points.Max(point => point.Value));
        Assert.True(note.HasBend);
    }

    [Fact]
    public void Curve_OfAVibratoOnTheTiedPartOnly_IsAWaveFromThereOn()
    {
        var note = new Rig(Header + ":4 3.5 -.5{v} r r | r.1 |").Note;

        var curve = note.Curve!;

        Assert.True(note.HasVibrato);
        Assert.False(curve.HasPoints);
        Assert.All(curve.Points.Where(point => point.Tick <= Quarter), point => Assert.Equal(0, point.Value));
        Assert.Contains(curve.Points, point => point.Tick > Quarter && point.Value != 0);
    }

    [Fact]
    public void ASlideOnTheLastTiedPart_IsAMarkOfTheWholeNote()
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 3.5 -.5 5.5 r | r.1 |");
        ScoreFacts.AllNotes(score).ElementAt(1).SlideOutType = SlideOutType.Shift;

        var note = RollModel.Build(score, 0, 0).NotesInBar(0)[0];

        Assert.Equal(SlideOutType.Shift, note.SlideOut);
        Assert.True(RollMarks.IsLit(RollMarks.FromChoice("Slide"), note.Marks));
        Assert.Null(note.Curve);
    }

    [Fact]
    public void ThePointTool_OnAHeldNote_EditsTheCurveOfTheWholeTie_AndUndoRestoresTheSong()
    {
        var rig = new Rig(HeldBendAndRelease);
        int last = rig.Note.Curve!.Points.Count - 1;
        var command = new RollCurvePointCommand(rig.Note.Item, CurveEdit.Move, last, 2 * Quarter, Semitone, RollCurveLimit.Guitar);

        EditTestHelper.AssertUndoRestoresBytes(rig.Score, command);
        var result = command.Apply(rig.Score);

        Assert.True(result.Success, result.Message);
        var curve = RollModel.Build(rig.Score, 0, 0).NotesInBar(0)[0].Curve!;
        Assert.Equal((2 * Quarter, Semitone), TicksAndValues(curve)[^1]);
        Assert.Equal(2 * Semitone, curve.Points.Max(point => point.Value));
    }

    [Fact]
    public void Curve_OfAWhammyBarDip_GoesBelowTheNote()
    {
        var rig = new Rig(OneNote, note => note.Beat.WhammyBarPoints = [new BendPoint(0, 0), new BendPoint(30, -FullBend), new BendPoint(WholeNotePosition, 0)]);

        var curve = rig.Note.Curve!;

        Assert.Equal(RollCurveSource.Whammy, curve.Source);
        Assert.Equal(RollCurveKind.Dip, curve.Kind);
        Assert.Equal([0, -2 * Semitone, 0], curve.Points.Select(point => point.Value));
    }

    [Fact]
    public void Curve_OfADrumHit_IsNone()
    {
        var rig = new Rig(Drums, Bend((0, 0), (WholeNotePosition, FullBend)));

        Assert.Null(rig.Note.Curve);
    }

    // ----- Labels (FR-F09) -----

    [Theory]
    [InlineData(0, "")]
    [InlineData(QuarterTone, "+1/4")]
    [InlineData(Semitone, "+1/2")]
    [InlineData(3 * QuarterTone, "+3/4")]
    [InlineData(2 * Semitone, "+full")]
    [InlineData(3 * Semitone, "+1 1/2")]
    [InlineData(4 * Semitone, "+2")]
    [InlineData(-Semitone, "-1/2")]
    [InlineData(-2 * Semitone, "-full")]
    [InlineData(100, "+0.2 st")]
    public void BendText_SaysHowFarAPointBends_InTheStepsOfAGuitar(int wheel, string expected)
    {
        Assert.Equal(expected, RollCurves.BendText(wheel));
    }

    [Fact]
    public void PointLabel_GivesThePitchTheNoteReachesAndTheBend()
    {
        var rig = new Rig(OneNote);
        var note = rig.Note;

        Assert.Equal(NoteNames.ToName(note.Pitch), RollCurves.PointLabel(note, new PitchWheelPoint(0, 0)));
        Assert.Equal($"{NoteNames.ToName(note.Pitch + 2)} +full", RollCurves.PointLabel(note, new PitchWheelPoint(0, 2 * Semitone)));
        Assert.Equal($"{NoteNames.ToName(note.Pitch - 1)} -1/2", RollCurves.PointLabel(note, new PitchWheelPoint(0, -Semitone)));
    }

    // ----- Painting (FR-F01, FR-F09, FR-F14) -----

    [Fact]
    public void Paint_ABentNote_DrawsItsCurveAndItsPoints_AndHidingThePointsKeepsTheCurve()
    {
        var rig = new Rig(OneNote, Bend((0, 0), (WholeNotePosition, FullBend)));
        var note = rig.Note;
        var colours = RollColours.Light;
        var (firstX, firstY) = RollCurves.PlaceOf(rig.View, note, note.Curve!.Points[0]);
        var (lastX, lastY) = RollCurves.PlaceOf(rig.View, note, note.Curve.Points[^1]);
        var midX = (int)((firstX + lastX) / 2);
        var midY = (int)((firstY + lastY) / 2);

        using var shown = rig.Render();
        rig.View.ShowCurvePoints = false;
        using var hidden = rig.Render();

        Assert.True(IsNear(shown.GetPixel((int)firstX + 1, (int)firstY + 1), colours.Marker), "The first point is not drawn.");
        Assert.False(IsNear(hidden.GetPixel((int)firstX + 1, (int)firstY + 1), colours.Marker), "Hidden points are still drawn.");
        Assert.True(HasColourNear(shown, midX, midY, colours.Marker), "The curve is not drawn.");
        Assert.True(HasColourNear(hidden, midX, midY, colours.Marker), "Hiding the points hid the curve.");
    }

    [Fact]
    public void Paint_ADraggedCurve_ReplacesTheNotesOwnUntilItIsReleased()
    {
        var rig = new Rig(OneNote, Bend((0, 0), (WholeNotePosition, FullBend)));
        var note = rig.Note;
        var colours = RollColours.Light;
        var dragged = new PitchWheelPoint[] { new(0, 0), new(Quarter, -Semitone) };
        var (lastX, lastY) = RollCurves.PlaceOf(rig.View, note, note.Curve!.Points[^1]);
        var (draggedX, draggedY) = RollCurves.PlaceOf(rig.View, note, dragged[^1]);

        using var before = rig.Render();
        rig.View.CurvePreview = new RollCurvePreview(note.Item, dragged, 1);
        using var during = rig.Render();

        Assert.True(IsNear(before.GetPixel((int)lastX - 1, (int)lastY + 1), colours.Marker));
        Assert.True(IsNear(during.GetPixel((int)draggedX - 1, (int)draggedY - 1), colours.Selected), "The dragged point is not drawn in the selection colour.");
        Assert.False(IsNear(during.GetPixel((int)lastX - 1, (int)lastY + 1), colours.Marker), "The old curve is still drawn.");
    }

    [Fact]
    public void Paint_AVibratoMark_DrawsAWaveWithoutPoints()
    {
        var rig = new Rig(OneNote, note => note.Vibrato = VibratoType.Wide);
        var note = rig.Note;
        var colours = RollColours.Light;
        var (_, middleY) = RollCurves.PlaceOf(rig.View, note, new PitchWheelPoint(0, 0));
        var (x, topY) = RollCurves.PlaceOf(rig.View, note, note.Curve!.Points.First(point => point.Value > 0));

        using var bitmap = rig.Render();

        Assert.True(topY < middleY, "The wave does not rise above the note.");
        Assert.True(HasColourNear(bitmap, (int)x, (int)topY, colours.Marker), "The wave is not drawn.");
        Assert.Null(RollCurves.PointAt(rig.Model, rig.View, x, topY));
    }

    // ----- Picking a point (FR-F14) -----

    [Fact]
    public void PointAt_FindsThePointNearThePointer_AndNothingWhenThePointsAreHidden()
    {
        var rig = new Rig(OneNote, Bend((0, 0), (30, FullBend), (WholeNotePosition, FullBend)));
        var (x, y) = RollCurves.PlaceOf(rig.View, rig.Note, rig.Note.Curve!.Points[1]);

        var hit = RollCurves.PointAt(rig.Model, rig.View, x + 2, y - 2);

        Assert.Equal(1, hit!.Index);
        Assert.Equal(rig.Note.Item, hit.Note.Item);
        Assert.Null(RollCurves.PointAt(rig.Model, rig.View, x + 40, y));
        rig.View.ShowCurvePoints = false;
        Assert.Null(RollCurves.PointAt(rig.Model, rig.View, x, y));
    }

    [Fact]
    public void PointAt_FindsNothingWhileTheRowsAreFoldedToAScale_AndTheSamePointAgainOnceUnfolded()
    {
        var rig = new Rig(OneNote, Bend((0, 0), (30, FullBend), (WholeNotePosition, FullBend)));
        var point = rig.Note.Curve!.Points[1];

        rig.View.FoldTo(RollFold.Of(RollScale.MajorOn(0)));
        var (foldedX, foldedY) = RollCurves.PlaceOf(rig.View, rig.Note, point);
        Assert.Null(RollCurves.PointAt(rig.Model, rig.View, foldedX, foldedY));

        // The unfolded view scrolls to keep the middle pitch, so the point is placed again.
        rig.View.FoldTo(null);
        var (x, y) = RollCurves.PlaceOf(rig.View, rig.Note, point);
        Assert.NotNull(RollCurves.PointAt(rig.Model, rig.View, x, y));
    }

    // ----- The curve rules (FR-F02, FR-F03, FR-F10, FR-F12) -----

    private static readonly PitchWheelPoint[] Rise = [new(0, 0), new(480, Semitone), new(960, 2 * Semitone)];

    [Fact]
    public void Add_PutsAPointBetweenTheEnds_InTimeOrder_AndRefusesAnEndOrAnOccupiedTick()
    {
        var added = RollCurveEdits.Add(Rise, Quarter, 720, Semitone, RollCurveLimit.Guitar);

        Assert.Equal([0, 480, 720, 960], added.Points!.Select(point => point.Tick));
        Assert.Equal(RollCurveEdits.Add(Rise, Quarter, 0, 0, RollCurveLimit.Guitar).Problem, RollCurveEdits.Add(Rise, Quarter, 960, 0, RollCurveLimit.Guitar).Problem);
        Assert.Equal("There is a point at that time already.", RollCurveEdits.Add(Rise, Quarter, 480, 0, RollCurveLimit.Guitar).Problem);
    }

    [Fact]
    public void Add_ToANoteWithoutACurve_MakesOneThatStartsAtTheNotesPitchAndHoldsToTheEnd()
    {
        var added = RollCurveEdits.Add([], Quarter, 480, Semitone, RollCurveLimit.Guitar);

        Assert.Equal([(0, 0), (480, Semitone), (Quarter, Semitone)], added.Points!.Select(point => (point.Tick, point.Value)));
    }

    [Fact]
    public void Move_KeepsTheEndsInTime_AndAnInnerPointBetweenItsNeighbours()
    {
        Assert.Equal([0, 300, 960], RollCurveEdits.Move(Rise, 1, 300, 0, RollCurveLimit.Guitar).Points!.Select(point => point.Tick));
        Assert.Equal([0, 480, 960], RollCurveEdits.Move(Rise, 2, 500, Semitone, RollCurveLimit.Guitar).Points!.Select(point => point.Tick));
        Assert.Equal([0, 480, 960], RollCurveEdits.Move(Rise, 0, 100, Semitone, RollCurveLimit.Guitar).Points!.Select(point => point.Tick));
        Assert.NotEmpty(RollCurveEdits.Move(Rise, 1, 960, 0, RollCurveLimit.Guitar).Problem);
        Assert.NotEmpty(RollCurveEdits.Move(Rise, 5, 300, 0, RollCurveLimit.Guitar).Problem);
    }

    [Fact]
    public void Delete_RemovesAnInnerPoint_ButTheFirstAndTheLastStay()
    {
        Assert.Equal([0, 960], RollCurveEdits.Delete(Rise, 1).Points!.Select(point => point.Tick));
        Assert.Equal("The first and the last point of a curve stay.", RollCurveEdits.Delete(Rise, 0).Problem);
        Assert.Equal("The first and the last point of a curve stay.", RollCurveEdits.Delete(Rise, 2).Problem);
    }

    [Fact]
    public void Limit_IsTwoSemitonesUpAndOneDown_ForAGuitar_AndRefusesAValueBeyondIt()
    {
        var limit = RollCurveLimit.Guitar;

        Assert.Equal((2 * Semitone, -Semitone), (limit.HighestWheel, limit.LowestWheel));
        Assert.Equal(2 * Semitone, limit.Clamp(5 * Semitone));
        Assert.Equal(-Semitone, limit.Clamp(-5 * Semitone));
        Assert.Equal("A pitch curve goes at most 2 semitones up and 1 semitone down. Change it with Bend up and down next to the Point tool (P).", limit.Sentence);
        Assert.Equal(limit.Sentence, RollCurveEdits.Move(Rise, 1, 480, 3 * Semitone, limit).Problem);
        Assert.Equal(limit.Sentence, RollCurveEdits.Add(Rise, Quarter, 720, -2 * Semitone, limit).Problem);
    }

    [Fact]
    public void ValueAt_RunsStraightBetweenThePoints()
    {
        Assert.Equal(Semitone / 2, RollCurves.ValueAt(Rise, 240));
        Assert.Equal(0, RollCurves.ValueAt([], 240));
        Assert.Equal(2 * Semitone, RollCurves.ValueAt(Rise, 5000));
    }

    [Fact]
    public void SnapWheel_GoesToAQuarterTone_OrWithShiftToASemitone()
    {
        Assert.Equal(3 * QuarterTone, RollCurves.SnapWheel(658, toSemitones: false));
        Assert.Equal(Semitone, RollCurves.SnapWheel(658, toSemitones: true));
        Assert.Equal(-QuarterTone, RollCurves.SnapWheel(-200, toSemitones: false));
    }

    // ----- The command (FR-B07): one undo step, exact undo, the rounding warning -----

    [Fact]
    public void Command_WritesTheEditedCurveAsTheExactWheel_AndUndoPutsEverythingBack()
    {
        var score = TestSongs.FromAlphaTex(OneNote);
        Bend((0, 0), (WholeNotePosition, FullBend))(ScoreFacts.AllNotes(score).First());
        var item = new SelectedItem(BeatPosition.Of(ScoreFacts.AllNotes(score).First().Beat), null);

        EditTestHelper.AssertUndoRestoresBytes(score, new RollCurvePointCommand(item, CurveEdit.Add, 0, 480, Semitone, RollCurveLimit.Guitar));

        var command = new RollCurvePointCommand(item, CurveEdit.Add, 0, 480, Semitone, RollCurveLimit.Guitar);
        Assert.True(command.Apply(score).Success);
        Assert.Equal([(0, 0), (480, Semitone), (Quarter, 2 * Semitone)], NotePerformances.Get(ScoreFacts.AllNotes(score).First())!.Wheel.Select(point => (point.Tick, point.Value)));
        Assert.Equal("Add curve point", command.Description);
        command.Undo(score);
        Assert.Null(NotePerformances.Get(ScoreFacts.AllNotes(score).First()));
    }

    [Fact]
    public void Command_RefusesADrumHit_AVibratoWave_AndAnUnchangedCurve_InPlainWords()
    {
        var drums = TestSongs.FromAlphaTex(Drums);
        var vibrato = TestSongs.FromAlphaTex(OneNote);
        ScoreFacts.AllNotes(vibrato).First().Vibrato = VibratoType.Slight;
        var plain = TestSongs.FromAlphaTex(OneNote);
        Bend((0, 0), (WholeNotePosition, FullBend))(ScoreFacts.AllNotes(plain).First());

        SelectedItem ItemOf(Score score) => new(BeatPosition.Of(ScoreFacts.AllNotes(score).First().Beat), null);

        Assert.Equal("A drum hit has no pitch curve.", new RollCurvePointCommand(ItemOf(drums), CurveEdit.Add, 0, 480, 0, RollCurveLimit.Guitar).Apply(drums).Message);
        Assert.Equal("This note has a vibrato wave, not points. The vibrato tools change it.", new RollCurvePointCommand(ItemOf(vibrato), CurveEdit.Add, 0, 480, 0, RollCurveLimit.Guitar).Apply(vibrato).Message);
        Assert.Equal("The curve is as it was.", new RollCurvePointCommand(ItemOf(plain), CurveEdit.Move, 1, 960, 2 * Semitone, RollCurveLimit.Guitar).Apply(plain).Message);
        Assert.Equal("The first and the last point of a curve stay.", new RollCurvePointCommand(ItemOf(plain), CurveEdit.Delete, 0, 0, 0, RollCurveLimit.Guitar).Apply(plain).Message);
    }

    [Fact]
    public void AGuitarProSave_RoundsTheEditedCurve_AndWarnsOnce_AndADipBelowTheNoteIsDropped()
    {
        var up = TestSongs.FromAlphaTex(OneNote);
        var down = TestSongs.FromAlphaTex(OneNote);
        NotePerformances.Set(ScoreFacts.AllNotes(up).First(), new NotePerformance(PitchWheel: [new(0, 0), new(480, QuarterTone + 100)]));
        NotePerformances.Set(ScoreFacts.AllNotes(down).First(), new NotePerformance(PitchWheel: [new(0, 0), new(480, -Semitone)]));

        Assert.Contains("pitch wheel became bend or vibrato (1 note)", NotePerformances.RoundingWarning(up));
        Assert.Contains("pitch wheel dropped, it only goes below the note (1 note)", NotePerformances.RoundingWarning(down));
    }

    // ----- The Point tool's mouse (FR-B07, FR-F02, FR-F03, FR-F10, FR-C25) -----

    private const int Eighth = 480;
    private const string ThreePoints = "0:0,30:4,60:4";

    private static Action<Note> BendOf(string points) => Bend([.. points.Split(',').Select(text => text.Split(':')).Select(parts => (int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture)))]);

    /// <summary>A screen, the roll model of its first staff, a viewport of 0.1 pixel per tick (a quarter is 96 px) and the Point tool on a 1/8 grid.</summary>
    private sealed class PointRig
    {
        public PointRig(string alphaTex, Action<Note>? prepare = null, bool isDrums = false)
        {
            Screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
            if (prepare is not null)
            {
                prepare(ScoreFacts.AllNotes(Screen.Score).First());
            }

            View = new RollViewport { Width = 900, Height = 400 };
            Gestures = new RollGestures(Reload(), View) { Tool = RollTool.Point, GridStepTicks = Eighth, PencilTicks = Quarter, IsDrumStaff = isDrums };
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

        public RollNote Note => Model.NotesInBar(0)[0];

        public IReadOnlyList<PitchWheelPoint>? Wheel => NotePerformances.Get(ScoreFacts.AllNotes(Screen.Score).First())?.Wheel;

        public (double X, double Y) Place(int index) => RollCurves.PlaceOf(View, Note, Note.Curve!.Points[index]);

        public (double X, double Y) OnNote(int tick) => (View.XOf(Note.Start + tick) + 1, View.YOf(Note.Pitch) + (View.RowHeight / 2));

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

        public RollAction? Click((double X, double Y) at, int clickCount = 1, RollButton button = RollButton.Left, RollModifiers modifiers = RollModifiers.None)
        {
            Gestures.Press(at.X, at.Y, button, modifiers, clickCount);
            Gestures.Release(at.X, at.Y);
            return Gestures.Finished;
        }

        /// <summary>Presses on a point, drags it by the pixels and releases.</summary>
        public RollAction? Drag(int index, double dx, double dy, RollModifiers modifiers = RollModifiers.None)
        {
            var (x, y) = Place(index);
            Gestures.Press(x, y, RollButton.Left, modifiers, 1);
            Gestures.Move(x + dx, y + dy, modifiers);
            Gestures.Release(x + dx, y + dy);
            return Gestures.Finished;
        }

        public EditResult Apply(RollAction? action)
        {
            var edit = Assert.IsType<RollCurveEdit>(action);
            var result = Screen.Apply(edit.Command);
            Reload();
            return result;
        }

        public List<(int Tick, int Value)> Points() => [.. Note.Curve!.Points.Select(point => (point.Tick, point.Value))];
    }

    [Fact]
    public void Point_DoubleClickOnANote_AddsAPointOnTheCurveAsItIs_SoTheSoundDoesNotChange()
    {
        var rig = new PointRig(OneNote, BendOf("0:0,60:4"));

        var result = rig.Apply(rig.Click(rig.OnNote(Eighth), clickCount: 2));

        Assert.True(result.Success, result.Message);
        Assert.Equal([(0, 0), (Eighth, Semitone), (Quarter, 2 * Semitone)], rig.Points());
    }

    [Fact]
    public void Point_DoubleClickOnANoteWithoutACurve_MakesAFlatCurveToDrag()
    {
        var rig = new PointRig(OneNote);

        rig.Apply(rig.Click(rig.OnNote(Eighth), clickCount: 2));

        Assert.Equal([(0, 0), (Eighth, 0), (Quarter, 0)], rig.Points());
    }

    [Fact]
    public void Point_AltClickOnANote_AddsAPointAtTheExactTickUnderThePointer_WhileAPlainClickOnlySelects()
    {
        var rig = new PointRig(OneNote, BendOf("0:0,60:4"));

        Assert.IsType<RollSelect>(rig.Click(rig.OnNote(Eighth)));
        rig.Apply(rig.Click(rig.OnNote(Eighth), modifiers: RollModifiers.Alt));

        Assert.Equal([0, (int)rig.View.TickAt(rig.OnNote(Eighth).X), Quarter], rig.Points().Select(point => point.Tick));
    }

    [Fact]
    public void Point_DragAPoint_MovesItToTheQuarterToneUnderThePointer_AsOneUndoStep()
    {
        var rig = new PointRig(OneNote, BendOf(ThreePoints));
        EditTestHelper.AssertUndoRestoresBytes(rig.Screen.Score, Assert.IsType<RollCurveEdit>(rig.Drag(1, 0, 10)).Command);

        var result = rig.Apply(rig.Drag(1, 0, 10));

        Assert.True(result.Success, result.Message);
        Assert.Equal([(0, 0), (Eighth, 3 * QuarterTone), (Quarter, 2 * Semitone)], rig.Points());
        Assert.Equal(1, rig.Screen.History.UndoSteps);
    }

    [Fact]
    public void Point_DragStraightUpOrDown_KeepsItsTimeBesideTheGrid()
    {
        var rig = new PointRig(OneNote, BendOf("0:0,20:4,60:4"));

        rig.Apply(rig.Drag(1, 0, 10));

        Assert.Equal((320, 3 * QuarterTone), rig.Points()[1]);
    }

    [Fact]
    public void Point_TakenAboveItsMiddleAndDraggedSideways_KeepsItsHeight()
    {
        var rig = new PointRig(OneNote, BendOf(ThreePoints));
        var (x, y) = rig.Place(1);

        rig.Gestures.Press(x, y - 5, RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(x + 48, y - 5, RollModifiers.None);
        rig.Gestures.Release(x + 48, y - 5);
        rig.Apply(rig.Gestures.Finished);

        Assert.Equal(2 * Semitone, rig.Points()[1].Value);
    }

    [Fact]
    public void Point_DragWithShift_SnapsToASemitone()
    {
        var rig = new PointRig(OneNote, BendOf(ThreePoints));

        rig.Apply(rig.Drag(1, 0, 10, RollModifiers.Shift));

        Assert.Equal(Semitone, rig.Points()[1].Value);
    }

    [Fact]
    public void Point_DragBeyondTheLimit_StopsAtTwoSemitonesUpAndOneDown()
    {
        var up = new PointRig(OneNote, BendOf("0:0,30:2,60:4"));
        var down = new PointRig(OneNote, BendOf("0:0,30:2,60:4"));

        Assert.Null(up.Drag(2, 0, -100));
        down.Apply(down.Drag(1, 0, 100));

        Assert.Equal(-Semitone, down.Points()[1].Value);
    }

    [Fact]
    public void Point_DragAnInnerPointSideways_MovesItInTimeOnTheGrid_AndKeepsItBetweenItsNeighbours()
    {
        var sideways = new PointRig(OneNote, BendOf("0:0,20:4,40:4,60:4"));
        var far = new PointRig(OneNote, BendOf("0:0,20:4,40:4,60:4"));

        sideways.Apply(sideways.Drag(1, 16, 0));
        far.Apply(far.Drag(1, 400, 0));

        Assert.Equal([0, Eighth, 640, Quarter], sideways.Points().Select(point => point.Tick));
        Assert.Equal([0, 639, 640, Quarter], far.Points().Select(point => point.Tick));
    }

    [Fact]
    public void Point_TheFirstPoint_KeepsItsTick_ButCanBeBentForAPreBend()
    {
        var rig = new PointRig(OneNote, BendOf(ThreePoints));

        rig.Apply(rig.Drag(0, 30, -14));

        Assert.Equal((0, Semitone), rig.Points()[0]);
    }

    [Fact]
    public void Point_WhileDragging_ShowsTheCurveAndTheLabel_AndPlaysThePitchItReaches_AndTheCurveGoesWhenReleased()
    {
        var rig = new PointRig(OneNote, BendOf(ThreePoints));
        var (x, y) = rig.Place(1);
        int pitch = rig.Note.Pitch;

        rig.Gestures.Press(x, y, RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(x, y + 14, RollModifiers.None);

        Assert.Equal([pitch + 1], rig.Gestures.Feedback.PitchesToHear);
        Assert.Equal(Semitone, rig.Gestures.Feedback.Curve!.Points[1].Value);
        Assert.Equal(1, rig.Gestures.Feedback.Curve.DraggedIndex);
        Assert.Equal($"{NoteNames.ToName(pitch + 1)} +1/2", rig.Gestures.Feedback.Status);

        rig.Gestures.Move(x, y + 15, RollModifiers.None);
        Assert.Empty(rig.Gestures.Feedback.PitchesToHear);

        rig.Gestures.Release(x, y + 15);
        Assert.Null(rig.Gestures.Feedback.Curve);
        Assert.Equal([pitch + 1], rig.Gestures.Feedback.PitchesToHear);
    }

    [Fact]
    public void Point_DoubleClickOrRightClickOnAPoint_DeletesIt_ButNotTheFirstOrTheLast()
    {
        var doubleClick = new PointRig(OneNote, BendOf("0:0,20:4,40:4,60:4"));
        var rightClick = new PointRig(OneNote, BendOf("0:0,20:4,40:4,60:4"));
        var first = new PointRig(OneNote, BendOf("0:0,20:4,40:4,60:4"));

        Assert.Null(doubleClick.Click(doubleClick.Place(1)));
        doubleClick.Apply(doubleClick.Click(doubleClick.Place(1), clickCount: 2));
        rightClick.Apply(rightClick.Click(rightClick.Place(2), button: RollButton.Right));
        var refused = first.Apply(first.Click(first.Place(0), button: RollButton.Right));

        Assert.Equal([0, 640, Quarter], doubleClick.Points().Select(point => point.Tick));
        Assert.Equal([0, 320, Quarter], rightClick.Points().Select(point => point.Tick));
        Assert.False(refused.Success);
        Assert.Equal("The first and the last point of a curve stay.", refused.Message);
    }

    [Fact]
    public void Point_RightClickOnEmptySpace_StillOpensTheMenu()
    {
        var rig = new PointRig(OneNote, BendOf(ThreePoints));

        Assert.IsType<RollOpenEmptyMenu>(rig.Click((rig.View.XOf(3 * Quarter), rig.View.YOf(rig.Note.Pitch + 8)), button: RollButton.Right));
    }

    [Fact]
    public void Point_OnADrumStaff_IsForbidden_AndDoesNothing()
    {
        var rig = new PointRig(Drums, BendOf(ThreePoints), isDrums: true);
        var (x, y) = (rig.View.XOf(0), rig.View.YOf(36) + (rig.View.RowHeight / 2));

        rig.Gestures.Move(x, y, RollModifiers.None);
        Assert.Equal(RollPointer.Forbidden, rig.Gestures.Feedback.Pointer);

        Assert.Null(rig.Click((x, y), clickCount: 2));
        rig.Gestures.Press(x, y, RollButton.Left, RollModifiers.None, 1);
        Assert.Equal(RollPointer.Forbidden, rig.Gestures.Feedback.Pointer);
        rig.Gestures.Release(x, y);
        Assert.Null(rig.Gestures.Finished);
    }

    [Fact]
    public void Point_HoverOnAPoint_ShowsTheMoveArrowAndTheLabel_AndHidingThePointsTakesThemAway()
    {
        var rig = new PointRig(OneNote, BendOf(ThreePoints));
        var (x, y) = rig.Place(1);

        rig.Gestures.Move(x, y, RollModifiers.None);
        Assert.Equal(RollPointer.Move, rig.Gestures.Feedback.Pointer);
        Assert.Equal($"{NoteNames.ToName(rig.Note.Pitch + 2)} +full", rig.Gestures.Feedback.Status);

        rig.View.ShowCurvePoints = false;
        rig.Gestures.Move(x, y, RollModifiers.None);
        Assert.Equal(RollPointer.Arrow, rig.Gestures.Feedback.Pointer);
        Assert.IsNotType<RollCurveEdit>(rig.Click((x, y), clickCount: 2));
    }

    [Fact]
    public void Point_OnEmptySpace_WorksAsTheSelectTool()
    {
        var rig = new PointRig(OneNote, BendOf(ThreePoints));
        var (x, y) = (rig.View.XOf(2 * Quarter), rig.View.YOf(rig.Note.Pitch + 6));

        rig.Gestures.Press(x, y, RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(x + 60, y + 60, RollModifiers.None);
        rig.Gestures.Release(x + 60, y + 60);

        Assert.IsType<RollSelect>(rig.Gestures.Finished);
    }

    [Fact]
    public void PointTool_HasTheKeyP_AndShowOrHidePointsHasShiftP_InTheRollScope()
    {
        Assert.Equal(EditorAction.RollPoint, EditorKeys.Find("P", ctrl: false, shift: false, EditorKeyScope.Roll)!.Action);
        Assert.Equal(EditorAction.ToggleCurvePoints, EditorKeys.Find("P", ctrl: false, shift: true, EditorKeyScope.Roll)!.Action);
    }

    // ----- A point on a curve that goes past the limit -----

    private static Action<Note> WhammyOf(int quarterTones) => note =>
    {
        note.Beat.WhammyBarType = WhammyType.Dive;
        note.Beat.WhammyBarPoints = new List<BendPoint> { new(0, 0), new(60, quarterTones) };
    };

    private static void AssertAPointOnTheCurve(PointRig rig, int tick)
    {
        var before = rig.Note.Curve!.Points.ToList();
        var command = Assert.IsType<RollCurveEdit>(rig.Click(rig.OnNote(tick), clickCount: 2, modifiers: RollModifiers.Alt)).Command;
        EditTestHelper.AssertUndoRestoresBytes(rig.Screen.Score, command);

        var result = rig.Screen.Apply(command);

        Assert.True(result.Success, result.Message);
        rig.Reload();
        var added = Assert.Single(rig.Wheel!, point => !before.Contains(point));
        Assert.False(RollCurveLimit.Guitar.Allows(added.Value));
        Assert.Equal(RollCurves.ValueAt(before, added.Tick), added.Value);
        Assert.Equal(before, rig.Wheel!.Where(point => point != added));
    }

    [Theory]
    [InlineData(400)]
    [InlineData(720)]
    public void Point_OnABigBend_LiesOnTheCurve_AndASaveStillHoldsABend(int tick)
    {
        var rig = new PointRig(OneNote, BendOf("0:0,30:6,60:6"));

        AssertAPointOnTheCurve(rig, tick);

        using var folder = new TempFolder("curvepoint");
        string path = Path.Combine(folder.Path, "bend.gp");
        Assert.Equal("", RollSaveRig.Saver().Save(rig.Screen.Score, path, null, out _));
        var saved = ScoreFacts.AllNotes(EditorSongs.Open(path, "", "").Song!.Score).First();
        Assert.True(saved.HasBend);
        Assert.Equal(VibratoType.None, saved.Vibrato);
    }

    [Theory]
    [InlineData(-4, 720)]
    [InlineData(-12, 480)]
    public void Point_OnADeepWhammyDive_LiesOnTheCurve(int quarterTones, int tick)
    {
        AssertAPointOnTheCurve(new PointRig(OneNote, WhammyOf(quarterTones)), tick);
    }

    [Fact]
    public void Point_ANewHeightBeyondTheLimit_IsStillRefused()
    {
        var points = new List<PitchWheelPoint> { new(0, 0), new(960, 1536) };

        var result = RollCurveEdits.Add(points, 960, 480, 1536, RollCurveLimit.Guitar);

        Assert.Equal(RollCurveLimit.Guitar.Sentence, result.Problem);
    }

    [Theory]
    [InlineData(":4 3.5{b (0 4)} -.5{b (0 4)} r r | r.1 |", 3 * Quarter / 2)]
    [InlineData(":4 3.5{b (0 4)} -.5 r r | r.1 |", 5 * Quarter / 2)]
    public void Curve_OfATieWhoseFirstCurveIsLongerThanItsPart_HasItsPointsInTimeOrder(string notes, int soundTicks)
    {
        var rig = new Rig(Header + notes, note => NotePerformances.Set(note, new NotePerformance(LengthTicks: soundTicks)));

        var ticks = rig.Note.Curve!.Points.Select(point => point.Tick).ToList();

        Assert.Equal(ticks.Distinct().Order(), ticks);
    }
}
