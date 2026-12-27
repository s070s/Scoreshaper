using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using GuitarProWizard.Core.Loading;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Editing;

public class BendRampTests
{
    private const int Quarter = 960;
    private const int Semitone = BendCurve.WheelPerSemitone;

    private static readonly PitchWheelPoint[] Shape = [new(0, 0), new(240, 1024), new(480, 512)];

    private static BendRampCommand Ramp(int start, int end, RampCurve curve = RampCurve.Straight, int influence = 100) =>
        new(VelocityTestSong.FirstBar(), start, end, curve, influence);

    private static Score Plain() => TestSongs.FromAlphaTex(VelocityTestSong.Tex);

    /// <summary>A song whose four notes of the first bar all have the same curve (rises to 200 cents at the second point, then falls).</summary>
    private static Score WithCurves()
    {
        var score = Plain();
        foreach (var note in ScoreFacts.AllNotes(score).Take(4))
        {
            NotePerformances.Set(note, new NotePerformance(PitchWheel: Shape));
        }

        return score;
    }

    private static List<int> Peaks(Score score) =>
        [.. ScoreFacts.AllNotes(score).Take(4).Select(note => NotePerformances.Get(note)?.Wheel.MaxBy(point => Math.Abs(point.Value))?.Value ?? 0)];

    [Fact]
    public void Straight_FirstNoteGetsTheStart_LastTheEnd_TheOthersByTime_AndANoteWithoutBendGetsOneThatHoldsFromTheMiddle()
    {
        var score = Plain();

        Assert.True(Ramp(0, 300).Apply(score).Success);

        Assert.Equal([0, Semitone, 2 * Semitone, 3 * Semitone], Peaks(score));
        var note = ScoreFacts.AllNotes(score).ElementAt(2);
        Assert.Equal([new PitchWheelPoint(0, 0), new PitchWheelPoint(Quarter / 2, 2 * Semitone)], NotePerformances.Get(note)!.Wheel);
        Assert.Null(NotePerformances.Get(ScoreFacts.AllNotes(score).First()));
    }

    [Fact]
    public void ANoteTiedToAnotherPutsTheBendsTopAtTheMiddleOfTheWholeHeldSound()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 0.6 -.6 3.6 5.6 |");

        Assert.True(Ramp(300, 300).Apply(score).Success);

        var first = ScoreFacts.AllNotes(score).First();
        Assert.Equal(Quarter, NotePerformances.Get(first)!.Wheel[^1].Tick);
    }

    [Theory]
    [InlineData(RampCurve.SlowStart, 0, 171, 683, 1536)]
    [InlineData(RampCurve.FastStart, 0, 853, 1365, 1536)]
    public void Curved_SlowStartBuildsLate_FastStartArrivesEarly(RampCurve curve, int first, int second, int third, int last)
    {
        var score = Plain();

        Assert.True(Ramp(0, 300, curve).Apply(score).Success);

        Assert.Equal([first, second, third, last], Peaks(score));
    }

    [Fact]
    public void Down_NegativeAmountsBendBelowTheNote()
    {
        var score = Plain();

        Assert.True(Ramp(-100, -300).Apply(score).Success);

        Assert.Equal([-512, -853, -1195, -1536], Peaks(score));
    }

    [Fact]
    public void Influence_0LeavesTheCurves_100GivesThePureRamp_50IsTheMeanKeepingEachCurvesShape()
    {
        var untouched = WithCurves();
        var refused = Ramp(0, 400, RampCurve.Straight, 0).Apply(untouched);
        Assert.False(refused.Success);
        Assert.Equal("No selected note changes with this ramp.", refused.Message);
        Assert.Equal([1024, 1024, 1024, 1024], Peaks(untouched));

        var pure = WithCurves();
        Assert.True(Ramp(0, 400).Apply(pure).Success);
        Assert.Equal([0, 683, 1365, 2048], Peaks(pure));
        Assert.Null(NotePerformances.Get(ScoreFacts.AllNotes(pure).First()));

        var mean = WithCurves();
        Assert.True(Ramp(0, 400, RampCurve.Straight, 50).Apply(mean).Success);
        Assert.Equal([512, 853, 1195, 1536], Peaks(mean));
        Assert.Equal([new PitchWheelPoint(0, 0), new PitchWheelPoint(240, 512), new PitchWheelPoint(480, 256)], NotePerformances.Get(ScoreFacts.AllNotes(mean).First())!.Wheel);
        Assert.Equal([new PitchWheelPoint(0, 0), new PitchWheelPoint(240, 1536), new PitchWheelPoint(480, 768)], NotePerformances.Get(ScoreFacts.AllNotes(mean).ElementAt(3))!.Wheel);
    }

    [Fact]
    public void Run_RefusesAmountsOutOfRange_AndOnlyTheSelectedNotesChange()
    {
        var score = Plain();

        Assert.Equal("The bend amounts are -1600 to 1600 cents.", Ramp(0, 1700).Apply(score).Message);
        Assert.Equal("Influence is 0 to 100%.", Ramp(0, 100, RampCurve.Straight, 101).Apply(score).Message);
        Assert.Equal("Nothing is selected.", new BendRampCommand([], 0, 100, RampCurve.Straight, 100).Apply(score).Message);

        var firstTwo = new BendRampCommand([.. VelocityTestSong.FirstBar().Take(2)], 100, 200, RampCurve.Straight, 100);
        Assert.True(firstTwo.Apply(score).Success);
        Assert.Equal([Semitone, 2 * Semitone, 0, 0], Peaks(score));
    }

    [Fact]
    public void Undo_RestoresTheFileExactly_WithAndWithoutCurves()
    {
        EditTestHelper.AssertUndoRestoresBytes(Plain(), Ramp(0, 300));
        EditTestHelper.AssertUndoRestoresBytes(WithCurves(), Ramp(0, 400, RampCurve.FastStart, 50));
    }

    [Fact]
    public void Save_MidiHoldsTheWheelExactly_GuitarProKeepsTheNearestBendAndWarnsOnce()
    {
        using var folder = new TempFolder("bendramp");
        var score = Plain();
        Assert.True(Ramp(0, 300).Apply(score).Success);

        string midi = Path.Combine(folder.Path, "ramp.mid");
        Assert.Equal("", VelocityTestSong.SaveAs(score, midi, out string midiWarning));
        Assert.Equal("", midiWarning);
        var wheel = MidiFile.Read(midi).GetTimedEvents().Where(timed => timed.Event is PitchBendEvent).Select(timed => (int)((PitchBendEvent)timed.Event).PitchValue).ToList();
        Assert.Contains(8192 + (2 * Semitone), wheel);
        Assert.Contains(8192 + (3 * Semitone), wheel);

        string guitarPro = Path.Combine(folder.Path, "ramp.gp");
        Assert.Equal("", VelocityTestSong.SaveAs(score, guitarPro, out string warning));
        var bends = ScoreFacts.AllNotes(ScoreReader.LoadFile(guitarPro)).Take(4).Select(note => note.BendPoints?.Max(point => point.Value) ?? 0).ToList();
        Assert.Equal([0, 2, 4, 6], bends);
        Assert.Equal(1, warning.Split("rounded").Length - 1);
        Assert.Contains("pitch wheel became bend or vibrato (3 notes)", warning, StringComparison.Ordinal);
    }


    private const int Half = 2 * Quarter;

    private static readonly BeatPosition FirstBeat = new(0, 0, 0, 0, 0);

    private static PitchWheelPoint[] Wobble() =>
        [new(0, 0), new(480, 500), new(960, -500), new(1440, 500), new(Half, 0)];

    private static Score WithCurveOnTheFirstNote(string tex, PitchWheelPoint[] points)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" " + tex);
        NotePerformances.Set(ScoreFacts.AllNotes(score).First(), new NotePerformance(PitchWheel: points));
        return score;
    }

    private static IReadOnlyList<PitchWheelPoint> CurveOfTheFirstNote(Score score) => NotePerformances.Get(ScoreFacts.AllNotes(score).First())!.Wheel;

    private static ScaleLengthsCommand Scale(int beat, bool longer) => new([FirstBeat with { Beat = beat }], longer);

    [Fact]
    public void AShorterNote_KeepsTheCurveInsideItsNewLength_ALongerOneKeepsIt_AndUndoBringsTheOldOne()
    {
        var score = WithCurveOnTheFirstNote(":2 3.6 r |", [new(0, 0), new(Half, 1000)]);
        var shorter = Scale(0, longer: false);

        Assert.True(shorter.Apply(score).Success);

        Assert.Equal([new PitchWheelPoint(0, 0), new PitchWheelPoint(Quarter, 500)], CurveOfTheFirstNote(score));
        Assert.True(Scale(0, longer: true).Apply(score).Success);
        Assert.Equal([new PitchWheelPoint(0, 0), new PitchWheelPoint(Quarter, 500)], CurveOfTheFirstNote(score));

        var again = WithCurveOnTheFirstNote(":2 3.6 r |", [new(0, 0), new(Half, 1000)]);
        var undone = Scale(0, longer: false);
        Assert.True(undone.Apply(again).Success);
        undone.Undo(again);
        Assert.Equal([new PitchWheelPoint(0, 0), new PitchWheelPoint(Half, 1000)], CurveOfTheFirstNote(again));
    }

    [Fact]
    public void AShortenedVibrato_LeavesTheWheelAtTheCentre_WhenTheNoteEnds()
    {
        var score = WithCurveOnTheFirstNote(":2 3.6 5.6 |", Wobble());
        Assert.True(Scale(0, longer: false).Apply(score).Success);
        Assert.True(Scale(0, longer: false).Apply(score).Success);

        var midi = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score)));

        var late = midi.GetTimedEvents().Where(timed => timed.Time > Quarter / 2 && timed.Event is PitchBendEvent);
        Assert.All(late, timed => Assert.Equal(8192, (int)((PitchBendEvent)timed.Event).PitchValue));
    }

    [Fact]
    public void ShorteningTheSecondPieceOfATie_CutsTheCurveOfTheWholeSound()
    {
        var score = WithCurveOnTheFirstNote(":2 3.6 -.6 |", [new(0, 0), new(2 * Half, 1000)]);
        var shorter = Scale(1, longer: false);

        Assert.True(shorter.Apply(score).Success);

        Assert.Equal([new PitchWheelPoint(0, 0), new PitchWheelPoint(Half + Quarter, 750)], CurveOfTheFirstNote(score));
        shorter.Undo(score);
        Assert.Equal([new PitchWheelPoint(0, 0), new PitchWheelPoint(2 * Half, 1000)], CurveOfTheFirstNote(score));
    }
}
