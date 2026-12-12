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
}
