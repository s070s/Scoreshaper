using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class BendCurveTests
{
    private const int Quarter = 960;
    private const int Semitone = BendCurve.WheelPerSemitone;

    private static IReadOnlyList<(int Tick, int Value)> Curve(BendSettings settings, int noteTicks = Quarter) =>
        [.. BendCurve.Points(settings, noteTicks).Select(point => (point.Tick, point.Value))];

    [Theory]
    [InlineData(BendDirection.Up, 1, 0)]
    [InlineData(BendDirection.Down, 0, 1)]
    [InlineData(BendDirection.Both, 1, 1)]
    public void Direction_UpOnlyStaysAboveTheNote_DownOnlyBelow_BothSwingsAcrossIt(BendDirection direction, int up, int down)
    {
        var curve = Curve(new BendSettings(direction, 2, 100, BendShape.Sine, Quarter / 2));

        Assert.Equal(up, curve.Any(point => point.Value > 0) ? 1 : 0);
        Assert.Equal(down, curve.Any(point => point.Value < 0) ? 1 : 0);
    }

    [Fact]
    public void RangeAndDepth_DepthInCentsGives512WheelUnitsPerSemitone_AndNeverPassesTheRange()
    {
        var curve = Curve(new BendSettings(BendDirection.Up, 4, 250, BendShape.Triangle));

        Assert.Equal([(0, 0), (480, 1280)], curve);
        Assert.Equal(NotePerformance.MaxWheel, Curve(new BendSettings(BendDirection.Up, 16, 1600, BendShape.Triangle)).Max(point => point.Value));
        Assert.Equal("The depth is 1 to 200 cents (the bend range is 2 semitones).", new BendSettings(DepthCents: 201).Problem());
        Assert.Equal("The bend range is 1 to 16 semitones.", new BendSettings(RangeSemitones: 17).Problem());
    }

    [Fact]
    public void Sine_UpOnlyIsEightSamplesPerCycle_BothIsTheSineAroundTheNote()
    {
        var up = Curve(new BendSettings(BendDirection.Up, 2, 100, BendShape.Sine, 800));
        var both = Curve(new BendSettings(BendDirection.Both, 2, 100, BendShape.Sine, 800));

        Assert.Equal([0, 100, 200, 300, 400, 500, 600, 700], up.Select(point => point.Tick).Take(8));
        Assert.Equal([0, 75, 256, 437, 512, 437, 256, 75], up.Select(point => point.Value).Take(8));
        Assert.Equal([0, 362, 512, 362, 0, -362, -512, -362], both.Select(point => point.Value).Take(8));
    }

    [Fact]
    public void Triangle_Square_Saw_AndEnvelopeGiveTheirBreakpoints()
    {
        Assert.Equal([(0, 0), (240, 512), (720, -512)], Curve(new BendSettings(BendDirection.Both, 2, 100, BendShape.Triangle), Quarter).Take(3));
        Assert.Equal([(0, 512), (399, 512), (400, 0), (799, 0)], Curve(new BendSettings(BendDirection.Up, 2, 100, BendShape.Square, 800, 1), 800));
        Assert.Equal([(0, 0), (799, 512)], Curve(new BendSettings(BendDirection.Up, 2, 100, BendShape.Saw, 800, 1), 800));
        Assert.Equal([(0, 0), (200, -512), (600, -512), (800, 0)], Curve(new BendSettings(BendDirection.Down, 2, 100, BendShape.Envelope, 800, 1, 0, 25, 25), 801));
    }

    [Fact]
    public void Envelope_WithBothDirectionsSwingsUpAndThenDownOnTheNextCycle()
    {
        var curve = Curve(new BendSettings(BendDirection.Both, 2, 100, BendShape.Envelope, 400, 2, 0, 50, 50), 800);

        Assert.Equal([(0, 0), (200, 512), (400, 0), (600, -512)], curve);
    }

    [Fact]
    public void RateAndRepeats_ACycleLastsTheGivenTicks_RepeatsStopTheCurve_ZeroFillsTheNote()
    {
        var two = Curve(new BendSettings(BendDirection.Up, 2, 100, BendShape.Triangle, 400, 2), 2000);
        var fill = Curve(new BendSettings(BendDirection.Up, 2, 100, BendShape.Triangle, 400, 0), 1000);

        Assert.Equal([(0, 0), (200, 512), (400, 0), (600, 512)], two);
        Assert.Equal([0, 200, 400, 600, 800], fill.Select(point => point.Tick));
    }

    [Fact]
    public void Delay_HoldsTheCentreForAShareOfTheNote_ThenStartsTheFirstCycle()
    {
        var curve = Curve(new BendSettings(BendDirection.Up, 2, 100, BendShape.Triangle, 400, 1, 50), 1000);

        Assert.Equal([(0, 0), (499, 0), (500, 0), (700, 512)], curve);
    }

    [Fact]
    public void Problem_NamesEachValueOutOfRange()
    {
        Assert.Equal("", new BendSettings().Problem());
        Assert.Equal("A cycle is 60 to 15360 ticks long.", new BendSettings(CycleTicks: 10).Problem());
        Assert.Equal("Repeats are 0 (until the note ends) to 64.", new BendSettings(Repeats: 65).Problem());
        Assert.Equal("The delay is 0 to 90 percent of the note.", new BendSettings(DelayPercent: 95).Problem());
        Assert.Equal("The attack and the release together are at most 100 percent of the cycle.", new BendSettings(AttackPercent: 60, ReleasePercent: 60).Problem());
    }
}
