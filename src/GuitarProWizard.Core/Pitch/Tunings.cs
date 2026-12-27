using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Pitch;

/// <summary>
/// Tuning names and retune targets. Tunings are MIDI pitches from the lowest string to the highest
/// (alphaTab lists them the other way round: highest string first).
/// </summary>
public static class Tunings
{
    private const int HalfStep = 1;
    private const int WholeStep = 2;
    /// <summary>A drop tuning lowers the lowest string a whole step more than the others.</summary>
    private const int DropStep = 2;
    private const int PitchClassE = 4;
    private const int UsualGuitarStrings = 6;
    private const int UsualBassStrings = 4;
    private const string DropPrefix = "Drop ";
    private const int OneOctave = 12;
    /// <summary>D3: four or five strings that go no higher than this are a bass.</summary>
    internal const int HighestBassString = 50;

    private static readonly Dictionary<int, int[]> GuitarStandards = new()
    {
        [6] = [40, 45, 50, 55, 59, 64],
        [7] = [35, 40, 45, 50, 55, 59, 64],
        [8] = [30, 35, 40, 45, 50, 55, 59, 64],
    };

    private static readonly Dictionary<int, int[]> BassStandards = new()
    {
        [4] = [28, 33, 38, 43],
        [5] = [23, 28, 33, 38, 43],
        [6] = [23, 28, 33, 38, 43, 48],
    };

    /// <summary>
    /// Well-known tunings that are not standard or drop tunings: 6-string guitar ones, the 4-string ukulele and the
    /// 5-string banjo (open G). Lowest string first; the ukulele and the banjo have a short high string that is the
    /// first one, so their lists do not rise evenly.
    /// </summary>
    private static readonly (string Name, int[] Pitches)[] OpenTunings =
    [
        ("DADGAD", [38, 45, 50, 55, 57, 62]),
        ("Open G", [38, 43, 50, 55, 59, 62]),
        ("Open D", [38, 45, 50, 54, 57, 62]),
        ("Open E", [40, 47, 52, 56, 59, 64]),
        ("Open C", [36, 43, 48, 55, 60, 64]),
        ("Ukulele", [67, 60, 64, 69]),
        ("Banjo open G", [67, 50, 55, 59, 62]),
    ];

    /// <summary>Bass tunings that are not standard or drop tunings, lowest string first; without this name the high C would read as a moved low-B bass.</summary>
    private static readonly (string Name, int[] Pitches)[] BassTunings = [("Standard with high C", [28, 33, 38, 43, 48])];

    // The names a tuning takes with a flat note, and the same note as the app writes it.
    private static readonly (string Flat, string Sharp)[] SharpSpellings = [("Db", "C#"), ("Eb", "D#"), ("Gb", "F#"), ("Ab", "G#"), ("Bb", "A#")];

    /// <summary>Other names people use for the same tunings; compared without case.</summary>
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["E standard"] = "Standard",
        ["Half step down"] = "Eb standard",
        ["Whole step down"] = "D standard",
        ["D# standard"] = "Eb standard",
    };

    /// <summary>Lowest string first, as MIDI pitches with the capo left out.</summary>
    public static int[] LowToHigh(Staff staff) => staff.Tuning.Reverse().Select(pitch => (int)pitch).ToArray();

    /// <summary>A track with a bass sound, or any track that is not drums whose strings are 4 or 5 with the highest open string D3 or lower.</summary>
    public static bool IsBass(Track track) =>
        InstrumentFamilies.Of(track) == InstrumentFamily.Bass || (!track.IsPercussion && IsTunedAsABass(track.Staves.FirstOrDefault(staff => staff.IsStringed)));

    // Only the first staff with strings counts: a guitar with a bass staff below it stays a guitar.
    private static bool IsTunedAsABass(Staff? staff) => staff is not null && staff.Tuning.Count is 4 or 5 && staff.Tuning.Max() <= HighestBassString;

    /// <summary>
    /// The plain name of a tuning: "Standard", "Eb standard", "Drop D", "Drop C#", "DADGAD", "Open G", or its notes
    /// ("D A D F# A D") when it has no common name.
    /// </summary>
    public static string NameOf(IReadOnlyList<int> lowToHigh, bool isBass)
    {
        foreach (var (bassName, pitches) in BassTunings)
        {
            if (isBass && pitches.SequenceEqual(lowToHigh))
            {
                return bassName;
            }
        }

        var standards = isBass ? BassStandards : GuitarStandards;
        if (standards.TryGetValue(lowToHigh.Count, out int[]? standard))
        {
            string? name = StandardOrDropName(lowToHigh, standard);
            if (name != null)
            {
                return name;
            }
        }

        foreach (var (openName, pitches) in OpenTunings)
        {
            if (!isBass && pitches.SequenceEqual(lowToHigh))
            {
                return openName;
            }
        }

        return string.Join(" ", lowToHigh.Select(pitch => KeyNames.PitchClassName(pitch, useFlats: false)));
    }

    /// <summary>
    /// The name for a retune report, in the buyer's own wording. A drop tuning keeps the name of the 6-string guitar (or
    /// 4-string bass) it comes from, with NameOf's name beside it: "Drop D" on a 7-string guitar is "Drop D (7-string: Drop A)".
    /// </summary>
    public static string RetuneName(IReadOnlyList<int> lowToHigh, bool isBass)
    {
        string name = NameOf(lowToHigh, isBass);
        int usualStringCount = isBass ? UsualBassStrings : UsualGuitarStrings;
        var standards = isBass ? BassStandards : GuitarStandards;
        bool isDrop = name.StartsWith(DropPrefix, StringComparison.Ordinal);
        if (!isDrop || lowToHigh.Count == usualStringCount || !standards.TryGetValue(lowToHigh.Count, out int[]? standard))
        {
            return name;
        }

        int offset = lowToHigh[^1] - standard[^1];
        string usualName = KeyNames.PitchClassName(PitchClassE + offset - DropStep, useFlats: false);
        return $"{DropPrefix}{usualName} ({lowToHigh.Count}-string: {name})";
    }

    /// <summary>"Standard"/"Eb standard" for a standard tuning moved evenly, "Drop D"/"Drop C#" for its drop form, else null.</summary>
    private static string? StandardOrDropName(IReadOnlyList<int> lowToHigh, int[] standard)
    {
        int offset = lowToHigh[^1] - standard[^1];
        bool upperStringsMatch = Enumerable.Range(1, standard.Length - 1).All(index => lowToHigh[index] == standard[index] + offset);
        if (!upperStringsMatch)
        {
            return null;
        }

        int lowestOffset = lowToHigh[0] - standard[0];
        if (lowestOffset == offset)
        {
            // The name does not mind the octave: a tuning an octave down is still "Standard" or "Eb standard".
            int withinTheOctave = offset % OneOctave;
            // Named after where the E strings went, as players say: Eb standard, D standard, C# standard.
            bool useFlats = withinTheOctave == -HalfStep;
            return withinTheOctave == 0 ? "Standard" : $"{KeyNames.PitchClassName(PitchClassE + offset, useFlats)} standard";
        }

        bool isDrop = lowestOffset == offset - DropStep;
        return isDrop ? $"Drop {KeyNames.PitchClassName(lowToHigh[0], useFlats: false)}" : null;
    }

    /// <summary>The named tunings of a track with this many strings (name and pitches, lowest string first), for a tuning choice.</summary>
    /// <param name="highestString">The track's highest open string, when there is a track (see <see cref="TargetFor"/>).</param>
    public static IReadOnlyList<(string Name, int[] LowToHigh)> NamedFor(int stringCount, bool isBass, int? highestString = null)
    {
        var named = new List<(string Name, int[] LowToHigh)>();
        foreach (var target in Enum.GetValues<RetuneTarget>().Where(target => target != RetuneTarget.Custom))
        {
            int[]? pitches = TargetFor(target, stringCount, isBass, [], highestString);
            if (pitches != null)
            {
                named.Add((NameOf(pitches, isBass), pitches));
            }
        }

        named.AddRange((isBass ? BassTunings : OpenTunings).Where(tuning => tuning.Pitches.Length == stringCount));
        return named;
    }

    /// <summary>The name to compare in filters: aliases become their main name; case is ignored by callers.</summary>
    public static string MainName(string name)
    {
        string spelled = InSharps(name.Trim());
        return Aliases.TryGetValue(spelled, out string? main) ? main : spelled;
    }

    /// <summary>"Bb standard" as "A# standard" and "Drop Eb" as "Drop D#". "Eb standard" is the app's own spelling and stays.</summary>
    private static string InSharps(string name)
    {
        foreach (var (flat, sharp) in SharpSpellings)
        {
            if (flat != "Eb" && name.Equals($"{flat} standard", StringComparison.OrdinalIgnoreCase))
            {
                return $"{sharp} standard";
            }

            if (name.Equals($"{DropPrefix}{flat}", StringComparison.OrdinalIgnoreCase))
            {
                return $"{DropPrefix}{sharp}";
            }
        }

        return name;
    }

    /// <summary>
    /// The tuning a retune target gives a track with this many strings, or null when the target has no tuning for it
    /// (for example a 4-string ukulele). Custom tunings fit only tracks with the same number of strings.
    /// </summary>
    /// <param name="highestString">
    /// The track's highest open string, when there is a track: one that is an octave or more below the usual standard tuning gets the target an octave lower.
    /// </param>
    public static int[]? TargetFor(RetuneTarget target, int stringCount, bool isBass, int[] customLowToHigh, int? highestString = null)
    {
        if (target == RetuneTarget.Custom)
        {
            return customLowToHigh.Length == stringCount ? customLowToHigh : null;
        }

        var standards = isBass ? BassStandards : GuitarStandards;
        if (!standards.TryGetValue(stringCount, out int[]? standard))
        {
            return null;
        }

        // Compared with standard, not with the target: a track an octave down stays there for D standard and Drop C too.
        if (standard[^1] - highestString >= OneOctave)
        {
            standard = Moved(standard, -OneOctave, 0);
        }

        return target switch
        {
            RetuneTarget.Standard => Moved(standard, 0, 0),
            RetuneTarget.EbStandard => Moved(standard, -HalfStep, 0),
            RetuneTarget.DStandard => Moved(standard, -WholeStep, 0),
            RetuneTarget.DropD => Moved(standard, 0, -DropStep),
            RetuneTarget.DropCSharp => Moved(standard, -HalfStep, -DropStep),
            RetuneTarget.DropC => Moved(standard, -WholeStep, -DropStep),
            _ => null,
        };
    }

    /// <summary>Why a retune target gives a track no tuning: the string counts it is made for, as one plain sentence.</summary>
    public static string WhyNoTuningFor(RetuneTarget target, int[] customLowToHigh, int stringCount)
    {
        if (target == RetuneTarget.Custom)
        {
            return $"your custom tuning has {customLowToHigh.Length} strings and this track has {stringCount}.";
        }

        // The 6-string guitar form names the target the way players do ("Drop D"), whatever the track's own count is.
        string name = RetuneName(TargetFor(target, UsualGuitarStrings, isBass: false, customLowToHigh) ?? [], isBass: false);
        return $"{name} is for {StringRange(GuitarStandards)}-string guitars and {StringRange(BassStandards)}-string basses.";
    }

    /// <summary>The standard bass of this many strings, the lowest first.</summary>
    internal static IReadOnlyList<int> StandardBass(int stringCount) => BassStandards[stringCount];

    private static string StringRange(Dictionary<int, int[]> standards) => $"{standards.Keys.Min()}-{standards.Keys.Max()}";

    private static int[] Moved(int[] standard, int allStrings, int lowestStringExtra)
    {
        var moved = standard.Select(pitch => pitch + allStrings).ToArray();
        moved[0] += lowestStringExtra;
        return moved;
    }

    /// <summary>Reads a custom tuning such as "D2 A2 D3 G3 B3 E4" (lowest string first; octave numbers needed).</summary>
    public static bool TryParseCustom(string? text, out int[] lowToHigh, out string error)
    {
        lowToHigh = [];
        error = "";
        string[] names = (text ?? "").Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
        if (names.Length < MinimumStrings || names.Length > MostStrings)
        {
            error = $"A tuning needs {MinimumStrings} to {MostStrings} notes with octave numbers, lowest string first, for example D2 A2 D3 G3 B3 E4.";
            return false;
        }

        var pitches = new List<int>();
        foreach (string name in names)
        {
            if (!NoteNames.TryParse(name, out int pitch))
            {
                error = $"\"{name}\" is not a note. Write notes with octave numbers, for example D2 A2 D3 G3 B3 E4.";
                return false;
            }

            pitches.Add(pitch);
        }

        lowToHigh = [.. pitches];
        return true;
    }

    public const int MinimumStrings = 3;
    public const int MostStrings = 10;

    /// <summary>The highest string number a tool takes. Above <see cref="MostStrings"/>, because a song from another program may have a track with more strings.</summary>
    public const int HighestStringNumber = 12;
}
