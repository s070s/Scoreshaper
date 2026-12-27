using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Editing;

public class BendCurveTests
{
    private const int Quarter = 960;
    internal const int Semitone = BendCurve.WheelPerSemitone;
    private const int Centre = 8192;
    private const string OneQuarter = "\\title \"T\" . \\track \"A\" :4 5.6 r r r |";
    private const string QuarterTiedToAWhole = "\\title \"T\" . \\track \"A\" :4 r r r 5.6 | -.6.1 |";

    /// <summary>The pitch-wheel events of the song's MIDI file, as (tick, wheel position).</summary>
    internal static List<(long Time, int Value)> WheelOf(Score score) =>
        [.. MidiFile.Read(new MemoryStream(GuitarProWizard.Core.Export.MidiWriter.ToBytes(score))).GetTimedEvents().Where(timed => timed.Event is PitchBendEvent)
            .Select(timed => (timed.Time, (int)((PitchBendEvent)timed.Event).PitchValue))];

    private static List<(long Time, int Value)> WheelOfAQuarterWith(params PitchWheelPoint[] points)
    {
        var score = TestSongs.FromAlphaTex(OneQuarter);
        NotePerformances.Set(ScoreFacts.AllNotes(score).First(), new NotePerformance(PitchWheel: points));

        // alphaTab puts its own centre event at the note start; the same position twice is one position of the wheel.
        return [.. WheelOf(score).Distinct()];
    }

    [Fact]
    public void MidiSave_WritesTheLineBetweenTwoPoints_EveryTenTicks_SoTheBendGlides()
    {
        var wheel = WheelOfAQuarterWith(new PitchWheelPoint(0, 0), new PitchWheelPoint(80, 1024));

        var line = Enumerable.Range(0, 9).Select(step => (10L * step, Centre + (128 * step)));
        Assert.Equal([.. line, (959L, Centre)], wheel);
    }

    [Fact]
    public void MidiSave_OfAFlatSlope_WritesOneEventForEvery32WheelSteps()
    {
        var wheel = WheelOfAQuarterWith(new PitchWheelPoint(0, 0), new PitchWheelPoint(320, 128));

        Assert.Equal([(0L, Centre), (80L, Centre + 32), (160L, Centre + 64), (240L, Centre + 96), (320L, Centre + 128), (959L, Centre)], wheel);
    }

    [Fact]
    public void MidiSave_OfPointsOneTickApart_KeepsTheJump_SoASquareStaysSquare()
    {
        var wheel = WheelOfAQuarterWith(new PitchWheelPoint(0, 512), new PitchWheelPoint(399, 512), new PitchWheelPoint(400, 0), new PitchWheelPoint(799, 0));

        Assert.Equal([(0L, Centre), (0L, Centre + 512), (399L, Centre + 512), (400L, Centre), (799L, Centre), (959L, Centre)], wheel);
    }

    private static List<SelectedItem> NoteOfBeat(int beat) => [new SelectedItem(new BeatPosition(0, 0, 0, 0, beat), null)];

    /// <summary>Saves as Guitar Pro (the save must succeed and warn of one rounded curve), reopens and gives the first note's bend as "position:height".</summary>
    private static string SavedBend(Score score)
    {
        using var folder = new TempFolder("bendfile");
        string path = Path.Combine(folder.Path, "bend.gp");

        string problem = new SongSaver(file => { File.Delete(file); return ""; }, _ => true, null, false).Save(score, path, null, out string warning);

        Assert.Equal("", problem);
        Assert.Contains("pitch wheel became bend or vibrato (1 note)", warning, StringComparison.Ordinal);
        var points = ScoreFacts.AllNotes(ScoreReader.LoadFile(path)).First().BendPoints;
        Assert.NotNull(points);
        return string.Join(' ', points.Select(point => FormattableString.Invariant($"{point.Offset:0.#}:{point.Value:0.#}")).Distinct());
    }

    // A quarter gets the whole cycle of the dialog's first settings; a dotted eighth ends while the curve is still near its top.
    [Theory]
    [InlineData(":4 5.6 r r r |", "8:0 22:2 38:2 52:0")]
    [InlineData("5.6.8{d} r.16 r.4 r.2 |", "10:0 30:2 50:2 60:1")]
    public void GuitarProSave_OfTheFirstSettingsOfBendAndVibrato_SavesTheNearestBend(string bar, string expected)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" " + bar);
        Assert.True(new BendCommand(NoteOfBeat(0), new BendSettings()).Apply(score).Success);

        Assert.Equal(expected, SavedBend(score));
    }

    [Theory]
    [InlineData("0:0 160:256 320:512 480:1024 640:512 800:0", "0:0 30:4 50:0")]
    [InlineData("0:0 240:512 480:1024 720:0", "0:0 30:4 45:0")]
    public void GuitarProSave_OfADrawnCurveWithTooManyPoints_KeepsItsStartPeakAndEnd(string wheel, string expected)
    {
        var score = TestSongs.FromAlphaTex(OneQuarter);
        var points = wheel.Split(' ').Select(pair => pair.Split(':'))
            .Select(parts => new PitchWheelPoint(int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture), int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture)));
        NotePerformances.Set(ScoreFacts.AllNotes(score).First(), new NotePerformance(PitchWheel: [.. points]));

        Assert.Equal(expected, SavedBend(score));
    }

    [Fact]
    public void GuitarProSave_OfARampOnATiedNote_MeasuresTheCurveAgainstTheWholeTie()
    {
        var score = TestSongs.FromAlphaTex(QuarterTiedToAWhole);
        Assert.True(new BendRampCommand(NoteOfBeat(3), 200, 200, RampCurve.Straight, 100).Apply(score).Success);

        Assert.Equal("0:0 30:4", SavedBend(score));
    }

    [Fact]
    public void GuitarProSave_OfAnEnvelopeOnATiedNote_SavesABendThatRisesAndFalls()
    {
        var score = TestSongs.FromAlphaTex(QuarterTiedToAWhole);
        var envelope = new BendSettings(BendDirection.Up, 2, 200, BendShape.Envelope, 3840, 1);
        Assert.True(new BendCommand(NoteOfBeat(3), envelope).Apply(score).Success);

        Assert.Equal("0:0 12:4 36:4 48:0", SavedBend(score));
    }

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

        Assert.Equal([(0, 0), (480, 1280), (960, 0)], curve);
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

        Assert.Equal([(0, 0), (200, 512), (400, 0), (600, -512), (800, 0)], curve);
    }

    [Fact]
    public void RateAndRepeats_ACycleLastsTheGivenTicks_RepeatsStopTheCurve_ZeroFillsTheNote()
    {
        var two = Curve(new BendSettings(BendDirection.Up, 2, 100, BendShape.Triangle, 400, 2), 2000);
        var fill = Curve(new BendSettings(BendDirection.Up, 2, 100, BendShape.Triangle, 400, 0), 1000);

        Assert.Equal([(0, 0), (200, 512), (400, 0), (600, 512), (800, 0)], two);
        Assert.Equal([0, 200, 400, 600, 800, 1000], fill.Select(point => point.Tick));
    }

    [Fact]
    public void Delay_HoldsTheCentreForAShareOfTheNote_ThenStartsTheFirstCycle()
    {
        var curve = Curve(new BendSettings(BendDirection.Up, 2, 100, BendShape.Triangle, 400, 1, 50), 1000);

        Assert.Equal([(0, 0), (499, 0), (500, 0), (700, 512), (900, 0)], curve);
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
        Assert.Equal([(0.0, 0.0), (30.0, 4.0), (60.0, 0.0)], reopened[0].BendPoints!.Select(point => (point.Offset, point.Value)).Distinct());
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
        Assert.Equal("The attack and the release together are at most 100% of the cycle.", new BendSettings(Shape: BendShape.Envelope, AttackPercent: 60, ReleasePercent: 60).Problem());
    }

    // The last point stands at the end of the note (a Saw ends one tick before its jump back) and has the height the shape has there.
    [Theory]
    [InlineData(BendShape.Envelope, Quarter, Quarter, 0)]
    [InlineData(BendShape.Triangle, Quarter, 2 * Quarter, 0)]
    [InlineData(BendShape.Saw, 2 * Quarter, Quarter, 256)]
    [InlineData(BendShape.Triangle, 2 * Quarter, Quarter, 512)]
    [InlineData(BendShape.Sine, 4 * Quarter, Quarter, 256)]
    public void TheShapeEndsAtTheEndOfTheNote_AtTheHeightItHasThere(BendShape shape, int cycle, int note, int lastValue)
    {
        var curve = Curve(new BendSettings(BendDirection.Up, 2, 100, shape, cycle), note);

        Assert.InRange(curve[^1].Value, lastValue - 1, lastValue + 1);
        Assert.Equal(note, curve[^1].Tick);
    }

    [Fact]
    public void Triangle_WithACycleOfAQuarterOnAHalfNote_ComesBackTwice()
    {
        var curve = Curve(new BendSettings(BendDirection.Up, 2, 100, BendShape.Triangle, Quarter), 2 * Quarter);

        Assert.Equal([(0, 0), (480, 512), (960, 0), (1440, 512), (1920, 0)], curve);
    }

    [Fact]
    public void NoShapeGivesAFlatCurve_AndItsTicksAlwaysRise_InsideTheNote()
    {
        int[] cycles = [240, 480, 960, 1920, 3840];
        int[] notes = [240, 960, 1920];
        int[] delays = [0, 50];
        var cases = from shape in Enum.GetValues<BendShape>()
                    from direction in Enum.GetValues<BendDirection>()
                    from cycle in cycles
                    from note in notes
                    from delay in delays
                    select (Settings: new BendSettings(direction, 2, 100, shape, cycle, 0, delay), Note: note);

        foreach (var (settings, note) in cases)
        {
            var curve = Curve(settings, note);

            Assert.True(curve.Any(point => point.Value != 0), $"{settings} on {note} is flat");
            Assert.All(curve.Zip(curve.Skip(1)), pair => Assert.True(pair.First.Tick < pair.Second.Tick, $"{settings} on {note}"));
            Assert.InRange(curve[^1].Tick, 0, note);
        }
    }

    [Theory]
    [InlineData(BendShape.Sine, BendDirection.Up)]
    [InlineData(BendShape.Saw, BendDirection.Up)]
    [InlineData(BendShape.Square, BendDirection.Both)]
    public void TheLastRepeat_ComesBackToTheNotesOwnPitch(BendShape shape, BendDirection direction)
    {
        var curve = Curve(new BendSettings(direction, 2, 100, shape, 400, 1), 2000);

        Assert.Equal((400, 0), curve[^1]);
    }

    [Fact]
    public void AttackAndRelease_AreCheckedForTheEnvelopeOnly()
    {
        var sine = new BendSettings(BendDirection.Up, 2, 100, BendShape.Sine, 960, 0, 0, 70, 50);

        Assert.Equal("", sine.Problem());
        Assert.Contains(BendCurve.Points(sine, 960), point => point.Value > 0);
        Assert.Equal("The attack and the release together are at most 100% of the cycle.", (sine with { Shape = BendShape.Envelope }).Problem());
    }
}
