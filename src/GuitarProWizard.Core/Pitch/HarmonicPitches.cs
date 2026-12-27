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
        [31] = 3,
    };

    /// <summary>Harmonic places, in frets above the held fret → the value alphaTab and Guitar Pro keep for that place.</summary>
    private static readonly Dictionary<int, double> PlaceValues = new()
    {
        [2] = 2.4,
        [3] = 3.2,
        [4] = 4,
        [5] = 5,
        [7] = 7,
        [8] = 8.2,
        [9] = 9,
        [10] = 9.6,
        [12] = 12,
        [14] = 14.7,
        [15] = 14.7,
        [16] = 16,
        [17] = 17,
        [19] = 19,
        [21] = 21.7,
        [22] = 21.7,
        [24] = 24,
    };

    /// <summary>The value of the harmonic this many frets above the held fret, if there is one there.</summary>
    public static bool TryValueOfPlace(int place, out double value) => PlaceValues.TryGetValue(place, out value);

    /// <summary>The places that have this value (two places can share one).</summary>
    public static List<int> PlacesOfValue(double value) => [.. PlaceValues.Where(pair => Math.Abs(pair.Value - value) < Tolerance).Select(pair => pair.Key)];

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
