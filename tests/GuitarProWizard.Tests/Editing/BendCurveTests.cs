using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;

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
        Assert.Equal("", new BendSettings(DepthCents: 300).Problem());
        Assert.Equal("The depth is 1 to 1600 cents.", new BendSettings(DepthCents: 1601).Problem());
        Assert.Equal("The bend range is 1 to 16 semitones.", new BendSettings(RangeSemitones: 17).Problem());
    }

    [Fact]
    public void TheBendRangeSettingDoesNotChangeTheWheelValues()
    {
        var narrow = Curve(new BendSettings(BendDirection.Up, 2, 100, BendShape.Triangle));
        var wide = Curve(new BendSettings(BendDirection.Up, 12, 100, BendShape.Triangle));

        Assert.Equal(narrow, wide);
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

    // A Guitar Pro save keeps no wheel: a one-way curve becomes the nearest bend, a curve that swings up and down a vibrato, both named in the one rounding warning.
    [Fact]
    public void GuitarProSave_ARepeatingCurveBecomesVibrato_AOneWayCurveABend_AndTheWarningComesOnce()
    {
        using var folder = new TempFolder("bendgp");
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 5.6 7.6 |");
        var notes = ScoreFacts.AllNotes(score).ToList();
        NotePerformances.Set(notes[0], new NotePerformance(PitchWheel: BendCurve.Points(new BendSettings(BendDirection.Up, 4, 200, BendShape.Triangle), Quarter)));
        NotePerformances.Set(notes[1], new NotePerformance(PitchWheel: BendCurve.Points(new BendSettings(BendDirection.Both, 4, 200, BendShape.Sine, Quarter / 2), Quarter)));
        string path = Path.Combine(folder.Path, "bend.gp");

        string problem = new SongSaver(file => { File.Delete(file); return ""; }, _ => true, null, false).Save(score, path, null, out string warning);

        Assert.Equal("", problem);
        var reopened = ScoreFacts.AllNotes(ScoreReader.LoadFile(path)).ToList();
        Assert.Equal([(0.0, 0.0), (30.0, 4.0)], reopened[0].BendPoints!.Select(point => (point.Offset, point.Value)));
        Assert.Equal(VibratoType.Wide, reopened[1].Vibrato);
        Assert.False(reopened[1].HasBend);
        Assert.Equal(1, warning.Split("rounded").Length - 1);
        Assert.Contains("pitch wheel became bend or vibrato (2 notes)", warning, StringComparison.Ordinal);
        Assert.Equal(1024, NotePerformances.Get(notes[0])!.Wheel.Max(point => point.Value));
    }

    [Fact]
    public void GuitarProSave_ADownOnlyCurveIsNamedAsDropped_NotAsABend()
    {
        using var folder = new TempFolder("benddown");
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 5.6 7.6 |");
        var notes = ScoreFacts.AllNotes(score).ToList();
        NotePerformances.Set(notes[0], new NotePerformance(PitchWheel: BendCurve.Points(new BendSettings(BendDirection.Up, 4, 200, BendShape.Triangle), Quarter)));
        NotePerformances.Set(notes[1], new NotePerformance(PitchWheel: BendCurve.Points(new BendSettings(BendDirection.Down, 4, 200, BendShape.Triangle), Quarter)));
        string path = Path.Combine(folder.Path, "down.gp");

        string problem = new SongSaver(file => { File.Delete(file); return ""; }, _ => true, null, false).Save(score, path, null, out string warning);

        Assert.Equal("", problem);
        Assert.False(ScoreFacts.AllNotes(ScoreReader.LoadFile(path)).ElementAt(1).HasBend);
        Assert.Contains("pitch wheel became bend or vibrato (1 note)", warning, StringComparison.Ordinal);
        Assert.Contains("pitch wheel dropped, it only goes below the note (1 note)", warning, StringComparison.Ordinal);
    }

    [Fact]
    public void Problem_NamesEachValueOutOfRange()
    {
        Assert.Equal("", new BendSettings().Problem());
        Assert.Equal("A cycle is 60 to 15360 ticks long (960 = one beat).", new BendSettings(CycleTicks: 10).Problem());
        Assert.Equal("Repeats are 0 (until the note ends) to 64.", new BendSettings(Repeats: 65).Problem());
        Assert.Equal("The delay is 0 to 90 percent of the note.", new BendSettings(DelayPercent: 95).Problem());
        Assert.Equal("The attack and the release together are at most 100 percent of the cycle.", new BendSettings(AttackPercent: 60, ReleasePercent: 60).Problem());
    }
}
