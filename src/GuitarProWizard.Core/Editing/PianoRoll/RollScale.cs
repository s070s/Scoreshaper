using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;
using SkiaSharp;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The scale the roll highlights and Scale lock keeps notes in (FR-I01, FR-I03): a root note (pitch class 0-11, 0 = C) and one of the scales of
/// <see cref="ScaleCatalog"/>. Pitches are MIDI numbers; every answer stays inside 0-127.
/// </summary>
public sealed record RollScale(int Root, Scale Scale)
{
    private const int HighestPitch = 127;
    private const int MinorAboveRelativeMajor = 9;
    private const int SearchDistance = 12;

    private static readonly Scale Major = ScaleTable.All[0];
    private static readonly Scale NaturalMinor = ScaleTable.Find("Natural Minor") ?? ScaleTable.All[0];

    /// <summary>The scale a bar's key signature names: the major scale of a major key, the natural minor scale of a minor key (FR-I02).</summary>
    public static RollScale FromKeySignature(MasterBar bar)
    {
        int signature = (int)bar.KeySignature;
        int majorRoot = KeyNames.ClassOfSignature(signature);
        if (bar.KeySignatureType == KeySignatureType.Minor)
        {
            return new RollScale(KeyNames.Modulo(majorRoot + MinorAboveRelativeMajor, KeyNames.KeyCount), NaturalMinor);
        }

        return new RollScale(majorRoot, Major);
    }

    /// <summary>The scale of the catalog (built-in or "My scales") with this name on the root, or null when no scale has the name.</summary>
    public static RollScale? FromName(string name, int root)
    {
        var scale = ScaleCatalog.Find(name);
        return scale is null ? null : new RollScale(KeyNames.Modulo(root, KeyNames.KeyCount), scale);
    }

    /// <summary>The major scale on a root (pitch class 0-11): what a guessed major key lights up.</summary>
    public static RollScale MajorOn(int root) => new(KeyNames.Modulo(root, KeyNames.KeyCount), Major);

    /// <summary>The natural minor scale on a root (pitch class 0-11): what a guessed minor key lights up.</summary>
    public static RollScale NaturalMinorOn(int root) => new(KeyNames.Modulo(root, KeyNames.KeyCount), NaturalMinor);

    public bool Contains(int pitch) => Scale.Contains(Root, pitch);

    /// <summary>The number of the pitch's note in the scale, counted from the root as 1 (a seven-note scale gives 1 to 7); null when the pitch is not in the scale (FR-I08).</summary>
    public int? DegreeOf(int pitch)
    {
        int semitonesAboveRoot = KeyNames.Modulo(pitch - Root, KeyNames.KeyCount);
        for (int index = 0; index < Scale.Intervals.Count; index++)
        {
            if (Scale.Intervals[index] == semitonesAboveRoot)
            {
                return index + 1;
            }
        }

        return null;
    }

    /// <summary>The scale note nearest to the pitch; a pitch halfway between two scale notes goes up (GL39).</summary>
    public int Nearest(int pitch)
    {
        int start = Math.Clamp(pitch, 0, HighestPitch);
        for (int distance = 0; distance <= SearchDistance; distance++)
        {
            if (start + distance <= HighestPitch && Contains(start + distance))
            {
                return start + distance;
            }

            if (start - distance >= 0 && Contains(start - distance))
            {
                return start - distance;
            }
        }

        return start;
    }

    /// <summary>The next scale note above (direction 1) or below (direction -1) the pitch, whether the pitch is in the scale or not; the pitch itself at the end of the range.</summary>
    public int Step(int pitch, int direction)
    {
        int sign = Math.Sign(direction);
        if (sign == 0)
        {
            return pitch;
        }

        for (int distance = 1; distance <= SearchDistance; distance++)
        {
            int candidate = pitch + (sign * distance);
            if (candidate < 0 || candidate > HighestPitch)
            {
                return pitch;
            }

            if (Contains(candidate))
            {
                return candidate;
            }
        }

        return pitch;
    }
}

/// <summary>Which scale the roll lights up (FR-I01).</summary>
public enum RollScaleMode
{
    Off,
    FollowSong,
    Chosen,
}

/// <summary>
/// What the painter lights up: nothing, the scale of the song's key bar by bar (so a key change mid-song changes the tint from that bar on, GL41),
/// or one chosen scale for the whole song. A drum staff has no tint (GC19).
/// </summary>
public sealed record RollScaleView(RollScaleMode Mode, RollScale? Chosen = null, IReadOnlyList<RollScale>? BarScales = null)
{
    private const int NotesPerOctave = 12;

    /// <summary>The light tint of the rows in the scale.</summary>
    public static SKColor DefaultTint { get; } = new(70, 140, 230, 40);

    public static RollScaleView Off { get; } = new(RollScaleMode.Off);

    /// <summary>The scale of each bar's key signature.</summary>
    public static RollScaleView Following(Score score) =>
        new(RollScaleMode.FollowSong, null, [.. score.MasterBars.Select(RollScale.FromKeySignature)]);

    public static RollScaleView Of(RollScale chosen) => new(RollScaleMode.Chosen, chosen);

    public SKColor Tint { get; init; } = DefaultTint;

    /// <summary>True when the scale follows the song's key and the song changes key to a key with other notes: the bars do not all light the same rows (C major and A minor do).</summary>
    public bool ChangesKey => Mode == RollScaleMode.FollowSong && BarScales is { Count: > 0 } && BarScales.Any(scale => !SameNotes(scale, BarScales[0]));

    private static bool SameNotes(RollScale first, RollScale second) =>
        Enumerable.Range(0, NotesPerOctave).All(pitchClass => first.Contains(pitchClass) == second.Contains(pitchClass));

    /// <summary>The scale to light up in a bar (counted from 0), or null when nothing is lit there.</summary>
    public RollScale? ScaleAt(int bar) => Mode switch
    {
        RollScaleMode.Chosen => Chosen,
        RollScaleMode.FollowSong when BarScales is not null && bar >= 0 && bar < BarScales.Count => BarScales[bar],
        _ => null,
    };
}
