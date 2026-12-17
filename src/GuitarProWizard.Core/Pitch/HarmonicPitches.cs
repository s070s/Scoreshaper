namespace GuitarProWizard.Core.Pitch;

/// <summary>
/// How far above the fretted (or open) note a harmonic sounds, exactly as alphaTab computes it (Note.harmonicPitch),
/// so a moved harmonic keeps the pitch alphaTab and Guitar Pro play.
/// </summary>
public static class HarmonicPitches
{
    private const double Tolerance = 0.000001;

    /// <summary>Natural harmonic places: semitones above the open string → the fret where that harmonic rings.</summary>
    private static readonly Dictionary<int, int> NaturalNodes = new()
    {
        [12] = 12,
        [19] = 7,
        [24] = 5,
        [28] = 4,
    };

    /// <summary>Semitones a harmonic at this value adds (alphaTab's table; 0 where no harmonic rings).</summary>
    public static int Above(double value)
    {
        if (Math.Abs(value - 2.4) < Tolerance) return 36;
        if (Math.Abs(value - 2.7) < Tolerance) return 34;
        if (value < 3) return 0;
        if (value <= 3.5) return 31;
        if (value <= 4) return 28;
        if (value <= 5) return 24;
        if (value <= 6) return 34;
        if (value <= 7) return 19;
        if (value <= 8.5) return 36;
        if (value <= 9) return 28;
        if (value <= 10) return 34;
        if (value <= 11) return 0;
        if (value <= 12) return 12;
        if (value < 14) return 0;
        if (value <= 15) return 34;
        if (value <= 16) return 28;
        if (value <= 17) return 36;
        if (value <= 18) return 0;
        if (value <= 19) return 19;
        if (value <= 21) return 0;
        if (value <= 22) return 36;
        if (value <= 24) return 24;
        return 0;
    }

    /// <summary>True when a harmonic at this touch value rings at all (not one of the values where alphaTab and Guitar Pro sound nothing).</summary>
    public static bool Rings(double value) => Above(value) > 0;

    /// <summary>The fret of a natural harmonic that sounds this many semitones above the open string, if there is one.</summary>
    public static bool TryNaturalNode(int semitonesAboveOpen, out int fret) => NaturalNodes.TryGetValue(semitonesAboveOpen, out fret);
}
