using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Tests.Tracks;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

[Collection(AlphaTabCollection.Name)]
public class LeftOutMarkTests
{
    private const double Centre = 8192;
    private const double Semitone = 512;

    private const string Bent = ":1 7.3{be (0 0 15 4 60 4)";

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
