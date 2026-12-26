using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

[Collection(AlphaTabCollection.Name)]
public class LeftOutMarkTests
{
    private const double Centre = 8192;
    private const double Semitone = 512;

    private const string Bent = ":1 7.3{be (0 0 15 4 60 4)";

    /// <summary>A song with no left-out mark, or with one mark alone, has the wheel events alphaTab makes itself.</summary>
    [Theory]
    [InlineData(":4 0.6 2.6 3.6 0.6 |")]
    [InlineData(":1 7.3{be (0 0 15 4 60 4)} |")]
    [InlineData(":1 7.3{sod} |")]
    [InlineData(":1 7.3{v} |")]
    [InlineData(":1 (7.3){tb (0 -4)} |")]
    [InlineData(":1 7.3 |")]
    public void OneMarkAlone_KeepsTheWheelOfAlphaTab(string bars)
    {
        var score = TestSongs.FromAlphaTex("\\tempo 120 . " + bars);
        var file = new AlphaTab.Midi.MidiFile();
        new AlphaTab.Midi.MidiFileGenerator(score, ScoreReader.CreateAlphaTabSettings(), new AlphaTab.Midi.AlphaSynthMidiFileHandler(file, true)).Generate();

        var theirs = WheelEvents(AlphaTabBytes.ToArray(file.ToBinary()));

        Assert.Equal(theirs, WheelEvents(MidiWriter.ToBytes(score)));
    }

    private static List<string> WheelEvents(byte[] midi) =>
        [.. MidiFile.Read(new MemoryStream(midi)).GetTimedEvents()
            .Where(timed => timed.Event is PitchBendEvent)
            .Select(timed => $"{timed.Time} {(int)((PitchBendEvent)timed.Event).Channel} {((PitchBendEvent)timed.Event).PitchValue}")
            .Order(StringComparer.Ordinal)];

    [Fact]
    public void ABendWithVibrato_ShakesAroundTheBend()
    {
        var shaking = Differences(Wheel(Bent + " v} |"), Wheel(Bent + "} |"), 1920, 3700);

        Assert.All(shaking, value => Assert.InRange(value, -130, 130));
        Assert.True(shaking.Max() - shaking.Min() > 200, "no vibrato");
    }

    [Fact]
    public void ABendWithASlideDown_SlidesFromTheBentPitch()
    {
        var plain = Wheel(Bent + "} |");

        var wheel = Wheel(Bent + " sod} |");

        Assert.Equal(At(plain, 2000), At(wheel, 2000));
        Assert.Equal(At(plain, 2880) - (3 * Semitone), At(wheel, 3840), 10.0);
    }

    [Fact]
    public void ASlideWithVibrato_Shakes()
    {
        var wheel = Wheel(":1 7.3{v sod} |");

        var early = wheel.Where(bend => bend.Tick < 1920).Select(bend => bend.Value).ToList();
        Assert.True(early.Max() - early.Min() > 200, "no vibrato");
        Assert.True(At(wheel, 3839) < Centre - (2 * Semitone), "no slide");
    }

    [Fact]
    public void ASlideOffAHeldBend_StartsAtTheBentPitch_AndTheBendWritesNoMore()
    {
        var wheel = Wheel(":2 7.3{be (0 0 15 4 60 4)} -.3{sod} |");

        var slide = wheel.Where(bend => bend.Tick is >= 3360 and < 3840).Select(bend => bend.Value).ToList();
        Assert.Equal(slide.OrderByDescending(value => value), slide);
        Assert.Equal(At(wheel, 3359), slide[0], 40.0);
        Assert.True(slide[0] > Centre + Semitone, "not from the bent pitch");
        Assert.Equal(slide[0] - (3 * Semitone), slide[^1], 10.0);
    }

    [Fact]
    public void ABeatVibratoOverABend_ShakesAroundTheBend()
    {
        var shaking = Differences(Wheel(":1 (7.3{be (0 0 15 4 60 4)}){v} |"), Wheel(Bent + "} |"), 1920, 3700);

        Assert.All(shaking, value => Assert.InRange(value, -520, 520));
        Assert.True(shaking.Max() - shaking.Min() > 500, "no vibrato");
    }

    [Fact]
    public void ABendWithVibrato_ShakesOnlyOnceTheBendHasItsHeight()
    {
        // Up in the first quarter, held, and down in the last one.
        const string HeldAtTheTop = ":1 7.3{be (0 0 15 4 45 4 60 0)";
        var shaking = Wheel(HeldAtTheTop + " v} |");
        var plain = Wheel(HeldAtTheTop + "} |");

        Assert.All(Differences(shaking, plain, 0, 920), difference => Assert.Equal(0, difference, 1.0));
        var after = Differences(shaking, plain, 1000, 2800);
        Assert.True(after.Max() - after.Min() > 200, "no vibrato");
    }

    [Fact]
    public void ASlideInWithVibrato_ShakesAfterTheSlide()
    {
        var shaking = Wheel(":1 7.3{v sib} |");

        Assert.All(Differences(shaking, Wheel(":1 7.3{sib} |"), 0, 900), difference => Assert.Equal(0, difference, 1.0));
        var after = shaking.Where(bend => bend.Tick >= 1920).Select(bend => bend.Value).ToList();
        Assert.True(after.Max() - after.Min() > 200, "no vibrato");
    }

    [Fact]
    public void ASlideOffWithVibrato_DoesNotShakeWhileItSlidesOff()
    {
        var differences = Differences(Wheel(":1 7.3{v sod} |"), Wheel(":1 7.3{sod} |"), 3400, 3800);

        Assert.All(differences, difference => Assert.Equal(0, difference, 1.0));
    }

    [Fact]
    public void ADiveOverABend_EndsAtThePitchOfTheNote()
    {
        var wheel = Wheel(":1 (7.3{be (0 0 60 4)}){tb (0 -4)} | :4 5.3 r r r |");

        Assert.Equal(Centre, At(wheel, 3830), 30.0);
        Assert.Equal(Centre, At(wheel, 3940));
    }

    [Fact]
    public void ADiveWithVibrato_SwingsAroundTheFallingPitch()
    {
        var shaking = Differences(Wheel(":1 (7.3{v}){tb (0 -8)} |"), Wheel(":1 (7.3){tb (0 -8)} |"), 200, 3700);

        Assert.All(shaking, value => Assert.InRange(value, -200, 200));
        Assert.True(shaking.Max() - shaking.Min() > 200, "no vibrato");
    }

    [Fact]
    public void ADipWithASlideDown_GoesDownAtItsEnd()
    {
        var wheel = Wheel(":1 (7.3{sod}){tb (0 -4 0)} |");

        Assert.True(At(wheel, 1920) < Centre - Semitone, "no dip");
        Assert.True(At(wheel, 3839) < Centre - (2 * Semitone), "no slide");
    }

    [Fact]
    public void AChordWithABentNote_GetsTheWhammyBarOnce()
    {
        var score = TestSongs.FromAlphaTex("\\tempo 120 . :1 (7.3{be (0 0 60 4)} 5.4){tb (0 -4)} |");
        var events = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTimedEvents().ToList();

        var plainNote = events.Select(timed => timed.Event).OfType<NoteOnEvent>().Single(on => on.NoteNumber == 55);
        var last = events.Last(timed => timed.Time < 1920 && timed.Event is PitchBendEvent bend && bend.Channel == plainNote.Channel);

        // Half way the bend is a semitone up and the dive a semitone down.
        Assert.Equal(Centre, ((PitchBendEvent)last.Event).PitchValue, 100.0);
    }

    [Fact]
    public void ADiveOverABend_IsHeardAlsoRightAfterAnotherDive()
    {
        var wheel = Wheel(":2 (7.3){tb (0 -4)} (7.3{be (0 0 60 4)}){tb (0 -4)} |");

        // The bend is nearly up a tone and the dive nearly down a tone.
        Assert.Equal(Centre, At(wheel, 3800), 150.0);
    }

    [Fact]
    public void AHeldWhammyBar_CountsOnce_WhenTheSecondNoteOfTheChordIsBent()
    {
        var wheel = Wheel(":1 (7.3 5.4{be (0 0 60 4)}){tb (-4 -4)} |");

        // Half way the bend is a semitone up, and the whammy bar holds two semitones down.
        Assert.Equal(Centre - Semitone, At(wheel, 1920), 100.0);
    }

    [Fact]
    public void ASlideOffAfterTwoTies_StartsAtTheBentPitch()
    {
        var wheel = Wheel(":4 7.3{be (0 0 15 4 60 4)} -.3 -.3{sod} r |");

        // The slide off of the third beat begins at tick 2640.
        Assert.True(At(wheel, 2670) > Centre + Semitone, "not from the bent pitch");
        Assert.True(At(wheel, 2879) < At(wheel, 2670), "no slide");
    }

    [Theory]
    [InlineData(":4 7.3{be (0 4 60 4)} -.3 -.3{v} r |", 2879)]
    [InlineData(":4 7.3{be (0 4 60 4)} (-.3){v} r r |", 1919)]
    [InlineData(":4 7.3{be (0 4 60 4)} -.3 (-.3){v} r |", 2879)]
    [InlineData(":4 (7.3{be (0 4 60 4)}){v} r r r |", 959)]
    public void VibratoOnAHeldBend_SwingsAroundTheBentPitch(string bars, int until)
    {
        var wheel = Wheel(bars);

        var values = wheel.Where(bend => bend.Tick >= 480 && bend.Tick < until).Select(bend => bend.Value).ToList();

        Assert.NotEmpty(values);
        Assert.All(values, value => Assert.InRange(value, Centre + Semitone - 100, Centre + (3 * Semitone) + 100));
    }

    [Fact]
    public void ASlideToANoteAfterAHeldBend_EndsAtThatNotesPitch()
    {
        var wheel = Wheel(":4 5.3{be (0 0 15 4 60 4)} -.3{ss} 9.3 r |");

        Assert.Equal(Centre + (4 * Semitone), At(wheel, 1919), 10.0);
    }

    private static List<double> Differences(List<(double Tick, double Value)> marked, List<(double Tick, double Value)> plain, int from, int until) =>
        [.. Enumerable.Range(0, (until - from) / 40).Select(step => from + (step * 40)).Select(tick => At(marked, tick) - At(plain, tick))];

    private static double At(List<(double Tick, double Value)> wheel, double tick) => wheel.Last(bend => bend.Tick <= tick).Value;

    private static List<(double Tick, double Value)> Wheel(string bars)
    {
        var midi = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(TestSongs.FromAlphaTex("\\tempo 120 . " + bars))));
        return [.. midi.GetTimedEvents()
            .Where(timed => timed.Event is PitchBendEvent)
            .Select(timed => ((double)timed.Time, (double)((PitchBendEvent)timed.Event).PitchValue))];
    }
}
