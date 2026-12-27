namespace GuitarProWizard.Core.Editing;

/// <summary>Which way a pitch-wheel curve swings from the note's own pitch.</summary>
public enum BendDirection
{
    /// <summary>Only above the note.</summary>
    Up,

    /// <summary>Only below the note.</summary>
    Down,

    /// <summary>Above and below the note.</summary>
    Both,
}

/// <summary>The form of one cycle of a pitch-wheel curve.</summary>
public enum BendShape
{
    Sine,
    Triangle,
    Square,
    Saw,

    /// <summary>Rises over the attack, holds, then falls over the release (the cycle's share of the attack and the release is in the settings).</summary>
    Envelope,
}

/// <summary>
/// What a pitch-wheel curve is made of. <paramref name="RangeSemitones"/> is only kept so old saved presets still read (the MIDI file always sets 16 semitones for the wheel, see
/// <see cref="BendCurve.WheelPerSemitone"/>, and the dialog has no row for it); <paramref name="DepthCents"/> is how far the curve swings (100 = one semitone), up to the wheel's 16 semitones.
/// A cycle lasts <paramref name="CycleTicks"/> (a quarter note is 960) and is played <paramref name="Repeats"/> times (0 = until the note ends), after a
/// delay of <paramref name="DelayPercent"/> of the note. <paramref name="AttackPercent"/> and <paramref name="ReleasePercent"/> shape the envelope; the rest of its cycle holds.
/// </summary>
public sealed record BendSettings(
    BendDirection Direction = BendDirection.Up,
    int RangeSemitones = 2,
    int DepthCents = 100,
    BendShape Shape = BendShape.Sine,
    int CycleTicks = 960,
    int Repeats = 0,
    int DelayPercent = 0,
    int AttackPercent = 25,
    int ReleasePercent = 25)
{
    public const int LowestRange = 1;
    public const int HighestRange = 16;
    public const int CentsPerSemitone = 100;
    public const int ShortestCycle = 60;
    public const int LongestCycle = 15360;
    public const int MostRepeats = 64;
    public const int LongestDelayPercent = 90;
    private const int Whole = 100;

    /// <summary>"" when every value is in range, else the sentence that names the first one that is not.</summary>
    public string Problem()
    {
        if (RangeSemitones is < LowestRange or > HighestRange)
        {
            return $"The bend range is {LowestRange} to {HighestRange} semitones.";
        }

        if (DepthCents < 1 || DepthCents > HighestRange * CentsPerSemitone)
        {
            return $"The depth is 1 to {HighestRange * CentsPerSemitone} cents.";
        }

        if (CycleTicks is < ShortestCycle or > LongestCycle)
        {
            return $"A cycle is {ShortestCycle} to {LongestCycle} ticks long (960 = one beat).";
        }

        if (Repeats is < 0 or > MostRepeats)
        {
            return $"Repeats are 0 (until the note ends) to {MostRepeats}.";
        }

        if (DelayPercent is < 0 or > LongestDelayPercent)
        {
            return $"The delay is 0 to {LongestDelayPercent} percent of the note.";
        }

        // Only the envelope uses the two numbers; the other shapes keep whatever was typed for it.
        bool envelopeFits = Shape != BendShape.Envelope
            || (AttackPercent is >= 0 and <= Whole && ReleasePercent is >= 0 and <= Whole && AttackPercent + ReleasePercent <= Whole);
        return envelopeFits ? "" : "The attack and the release together are at most 100% of the cycle.";
    }
}

/// <summary>Makes the pitch-wheel points of a bend or vibrato from its settings, for one note.</summary>
public static class BendCurve
{
    /// <summary>The wheel units of one semitone: alphaTab's MIDI makes the full swing (8192) 16 semitones, and the MIDI file sets that range first.</summary>
    public const int WheelPerSemitone = 512;

    private const int SineSteps = 8;
    private const int WheelCentre = 0;
    private const double Whole = 100;

    /// <summary>
    /// The wheel points over a note <paramref name="noteTicks"/> long, in time order: the wheel at the centre first, then the delay, then each cycle of the shape
    /// until the repeats or the note end. Every cycle ends with its closing point back at the centre; the line to a corner past the note's end stops at the
    /// end, at the height it has there. The curve never leaves the wheel's range.
    /// </summary>
    public static IReadOnlyList<PitchWheelPoint> Points(BendSettings settings, int noteTicks)
    {
        int peak = Math.Min((int)Math.Round((double)settings.DepthCents * WheelPerSemitone / BendSettings.CentsPerSemitone), NotePerformance.MaxWheel);
        int delay = (int)(noteTicks * settings.DelayPercent / Whole);
        var points = new List<PitchWheelPoint> { new(0, WheelCentre) };
        if (delay > 1)
        {
            points.Add(new PitchWheelPoint(delay - 1, WheelCentre));
        }

        int cycles = settings.Repeats == 0 ? int.MaxValue : settings.Repeats;
        for (int cycle = 0; cycle < cycles; cycle++)
        {
            int start = delay + (cycle * settings.CycleTicks);
            if (start >= noteTicks)
            {
                break;
            }

            // The envelope has no lower half: with both directions it swings up and down on every other cycle.
            double flip = settings.Shape == BendShape.Envelope && settings.Direction == BendDirection.Both && cycle % 2 == 1 ? -1 : 1;
            foreach (var (offset, level) in Breakpoints(settings, flip))
            {
                var corner = new PitchWheelPoint(start + offset, (int)Math.Round(level * peak));
                if (corner.Tick >= noteTicks)
                {
                    EndAtNote(points, corner, noteTicks);
                    return points;
                }

                Put(points, corner.Tick, corner.Value);
            }
        }

        return points;
    }

    /// <summary>Ends the line from the last point to this corner (at or past the note's end) at the end of the note.</summary>
    private static void EndAtNote(List<PitchWheelPoint> points, PitchWheelPoint corner, int noteTicks)
    {
        var last = points[^1];
        // A jump that falls exactly on the end of the note is not written: the curve holds its value up to the jump.
        bool isJumpOnTheEnd = corner.Tick == noteTicks && last.Tick == noteTicks - 1;
        if (isJumpOnTheEnd)
        {
            return;
        }

        double share = (double)(noteTicks - last.Tick) / (corner.Tick - last.Tick);
        Put(points, noteTicks, (int)Math.Round(last.Value + (share * (corner.Value - last.Value))));
    }

    /// <summary>Adds the point, or gives the last point at that tick the new value.</summary>
    private static void Put(List<PitchWheelPoint> points, int tick, int value)
    {
        if (points[^1].Tick == tick)
        {
            points[^1] = new PitchWheelPoint(tick, value);
            return;
        }

        points.Add(new PitchWheelPoint(tick, value));
    }

    /// <summary>One cycle of the shape as (tick from the cycle start, level from -1 to 1 of the depth), the sign following the direction.</summary>
    private static IEnumerable<(int Tick, double Level)> Breakpoints(BendSettings settings, double flip)
    {
        int cycle = settings.CycleTicks;
        int half = cycle / 2;
        bool both = settings.Direction == BendDirection.Both;
        double sign = (settings.Direction == BendDirection.Down ? -1 : 1) * flip;
        IReadOnlyList<(int, double)> shape = settings.Shape switch
        {
            BendShape.Sine => SineBreakpoints(cycle, both),
            BendShape.Triangle => both ? [(0, 0), (cycle / 4, 1), (cycle * 3 / 4, -1)] : [(0, 0), (half, 1)],
            // In both directions the jump goes over the note's own pitch: one point there marks where the bend under a vibrato is.
            BendShape.Square when both => [(0, 0), (1, 1), (half - 1, 1), (half, -1), (cycle - 1, -1)],
            BendShape.Square => [(0, 1), (half - 1, 1), (half, 0), (cycle - 1, 0)],
            BendShape.Saw => both ? [(0, 0), (half - 1, 1), (half, -1), (cycle - 1, 0)] : [(0, 0), (cycle - 1, 1)],
            _ => EnvelopeBreakpoints(settings),
        };
        // The closing point: every cycle ends back at the note's own pitch.
        return shape.Select(point => (point.Item1, point.Item2 * sign)).Append((cycle, 0));
    }

    private static List<(int, double)> SineBreakpoints(int cycle, bool both)
    {
        var points = new List<(int, double)>();
        for (int step = 0; step < SineSteps; step++)
        {
            double angle = 2 * Math.PI * step / SineSteps;
            points.Add(((int)Math.Round((double)cycle * step / SineSteps), both ? Math.Sin(angle) : (1 - Math.Cos(angle)) / 2));
        }

        return points;
    }

    private static List<(int, double)> EnvelopeBreakpoints(BendSettings settings)
    {
        int attack = (int)(settings.CycleTicks * settings.AttackPercent / Whole);
        int hold = (int)(settings.CycleTicks * (Whole - settings.AttackPercent - settings.ReleasePercent) / Whole);
        return [(0, 0), (attack, 1), (attack + hold, 1)];
    }
}
