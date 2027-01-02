using System.Globalization;
using System.Text.RegularExpressions;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Pitch;

/// <summary>What a remap rule matches.</summary>
public enum RemapRuleKind
{
    /// <summary>A note name without octave (D): every D, in every octave, moves by the same number of semitones.</summary>
    PitchClass,

    /// <summary>A note name with octave (D2): only that pitch.</summary>
    ExactPitch,

    /// <summary>The size of the step from the beat before (M3): the beat moves so the step has the new size, in the same direction.</summary>
    Interval,

    /// <summary>A drum sound number marked as such (drum 38): only that drum, never a note.</summary>
    Drum,
}

/// <summary>One rule: <paramref name="From"/> becomes <paramref name="To"/>. A pitch class is 0-11, a pitch or drum sound 0-127, an interval 1-12 semitones.</summary>
public sealed record RemapRule(RemapRuleKind Kind, int From, int To);

/// <summary>
/// A remap table: a list of rules written as text, "D>G, D2>G2, M3>P4" (rules are separated by commas, semicolons or lines; "->" also
/// works as the arrow). Every rule reads the ORIGINAL pitches, so rules never chain: with D2>G2 and G2>A2 a D2 becomes G2 (not A2) and a
/// G2 becomes A2. A note is matched by an exact-pitch rule first, then by a pitch-class rule; a note neither matches follows its beat's
/// interval rule, else stays. Intervals are written m2 M2 m3 M3 P4 TT P5 m6 M6 m7 M7 P8 (1 to 12 semitones) and measure the step from the
/// lowest note of the beat before to the lowest note of this beat; the other notes of the beat move by the same amount. A drum rule is
/// marked ("drum 38>40"), since drums and low notes share their numbers.
/// </summary>
public sealed partial class PitchRemap
{
    private const string DrumMark = "drum ";
    private const int HighestDrumSound = 127;

    private static readonly string[] IntervalNames = ["", "m2", "M2", "m3", "M3", "P4", "TT", "P5", "m6", "M6", "m7", "M7", "P8"];

    private readonly Dictionary<int, int> byPitch = [];
    private readonly Dictionary<int, int> byPitchClass = [];
    private readonly Dictionary<int, int> byInterval = [];
    private readonly Dictionary<int, int> byDrum = [];

    private PitchRemap(IReadOnlyList<RemapRule> rules)
    {
        Rules = rules;
        foreach (var rule in rules)
        {
            var target = rule.Kind switch
            {
                RemapRuleKind.ExactPitch => byPitch,
                RemapRuleKind.PitchClass => byPitchClass,
                RemapRuleKind.Drum => byDrum,
                _ => byInterval,
            };
            target[rule.From] = rule.To;
        }
    }

    /// <summary>The table with no rule: every note stays (what the Remap pitches dialog starts with, before a row is changed).</summary>
    public static PitchRemap Empty { get; } = new([]);

    public IReadOnlyList<RemapRule> Rules { get; }

    /// <summary>The table written as text again, one rule after the other: parsing it gives the same table.</summary>
    public string Text => string.Join(", ", Rules.Select(NameOf));

    /// <summary>Reads the text. False with a plain sentence when it holds no rule, a rule that is not understood, or two rules for the same note or interval.</summary>
    public static bool TryParse(string? text, out PitchRemap table, out string error)
    {
        table = new PitchRemap([]);
        error = "";
        var rules = new List<RemapRule>();
        foreach (string part in RuleSeparator().Split(text ?? "").Select(part => part.Trim()).Where(part => part.Length > 0))
        {
            if (!TryParseRule(part, out var rule, out error))
            {
                return false;
            }

            if (rules.Any(known => known.Kind == rule.Kind && known.From == rule.From))
            {
                error = $"\"{part}\": the left side is already used by another rule.";
                return false;
            }

            rules.Add(rule);
        }

        if (rules.Count == 0)
        {
            error = "Type at least one rule, such as D>G.";
            return false;
        }

        table = new PitchRemap(rules);
        return true;
    }

    /// <summary>
    /// The new pitches of one beat's notes (same order). <paramref name="lowestBefore"/> is the lowest original pitch of the beat before in
    /// the same voice, or null when it has no note.
    /// </summary>
    public int[] MapBeat(IReadOnlyList<int> pitches, int? lowestBefore)
    {
        int shift = IntervalShift(pitches.Min(), lowestBefore);
        return pitches.Select(pitch => MapPitch(pitch, shift)).ToArray();
    }

    private int MapPitch(int pitch, int beatShift)
    {
        if (byPitch.TryGetValue(pitch, out int exact))
        {
            return exact;
        }

        int pitchClass = pitch % MusicLimits.SemitonesPerOctave;
        return byPitchClass.TryGetValue(pitchClass, out int target) ? pitch - pitchClass + target : pitch + beatShift;
    }

    private int IntervalShift(int lowest, int? lowestBefore)
    {
        if (lowestBefore is not { } before || lowest == before)
        {
            return 0;
        }

        int direction = lowest > before ? 1 : -1;
        return byInterval.TryGetValue(Math.Abs(lowest - before), out int size) ? direction * (size - Math.Abs(lowest - before)) : 0;
    }

    private static bool TryParseRule(string part, out RemapRule rule, out string error)
    {
        rule = new RemapRule(RemapRuleKind.PitchClass, 0, 0);
        error = $"\"{part}\" is not a rule. Write rules like D>G, D2>G2 or M3>P4.";
        bool isDrum = part.StartsWith(DrumMark, StringComparison.OrdinalIgnoreCase);
        string[] sides = (isDrum ? part[DrumMark.Length..] : part).Split(["->", ">"], StringSplitOptions.TrimEntries);
        if (sides.Length != 2 || !(isDrum ? TryParseDrumSides(sides, ref rule) : TryParseNoteSides(sides, ref rule)))
        {
            return false;
        }

        error = "";
        return true;
    }

    private static bool TryParseNoteSides(string[] sides, ref RemapRule rule)
    {
        if (!TryParseSide(sides[0], out var kind, out int from) || !TryParseSide(sides[1], out var targetKind, out int to) || kind != targetKind)
        {
            return false;
        }

        rule = new RemapRule(kind, from, to);
        return true;
    }

    private static bool TryParseDrumSides(string[] sides, ref RemapRule rule)
    {
        if (!TryParseDrumSound(sides[0], out int from) || !TryParseDrumSound(sides[1], out int to))
        {
            return false;
        }

        rule = new RemapRule(RemapRuleKind.Drum, from, to);
        return true;
    }

    private static bool TryParseDrumSound(string side, out int sound) =>
        int.TryParse(side, NumberStyles.None, CultureInfo.InvariantCulture, out sound) && sound <= HighestDrumSound;

    private static bool TryParseSide(string side, out RemapRuleKind kind, out int value)
    {
        side = LookAlikeLetters.ToLatin(side);
        int interval = Array.IndexOf(IntervalNames, side);
        if (interval > 0)
        {
            kind = RemapRuleKind.Interval;
            value = interval;
            return true;
        }

        if (NoteNames.TryParse(side, out value))
        {
            kind = RemapRuleKind.ExactPitch;
            return true;
        }

        // A pitch class is a note name in some octave; only its place in the octave counts.
        kind = RemapRuleKind.PitchClass;
        if (!PitchClassPattern().IsMatch(side) || !NoteNames.TryParse(side + "4", out int inFourthOctave))
        {
            value = 0;
            return false;
        }

        value = KeyNames.Modulo(inFourthOctave, MusicLimits.SemitonesPerOctave);
        return true;
    }

    /// <summary>The pitch an exact-pitch rule gives this pitch, or null when no exact rule names it.</summary>
    public int? ExactTarget(int pitch) => byPitch.TryGetValue(pitch, out int target) ? target : null;

    /// <summary>True when the table names drums with their mark; one without it is from before drums had rows of their own.</summary>
    public bool HasDrumRules => byDrum.Count > 0;

    /// <summary>
    /// The sound a drum becomes, or null when it stays. A table with no drum rule changes drums by its exact-pitch rules, but only when
    /// drums alone are selected, so a note's rule never takes the drum of the same number with it.
    /// </summary>
    public int? DrumTarget(int sound, bool drumsAlone)
    {
        if (HasDrumRules)
        {
            return byDrum.TryGetValue(sound, out int target) ? target : null;
        }

        return drumsAlone ? ExactTarget(sound) : null;
    }

    /// <summary>The name of an interval of 1 to 12 semitones (M3).</summary>
    public static string IntervalName(int semitones) => IntervalNames[semitones];

    /// <summary>One rule as the table text writes it.</summary>
    public static string NameOf(RemapRule rule) => rule.Kind switch
    {
        RemapRuleKind.Interval => $"{IntervalNames[rule.From]}>{IntervalNames[rule.To]}",
        RemapRuleKind.ExactPitch => $"{NoteNames.ToName(rule.From)}>{NoteNames.ToName(rule.To)}",
        RemapRuleKind.Drum => string.Create(CultureInfo.InvariantCulture, $"{DrumMark}{rule.From}>{rule.To}"),
        _ => $"{KeyNames.PitchClassName(rule.From, false)}>{KeyNames.PitchClassName(rule.To, false)}",
    };

    [GeneratedRegex(@"[,;\r\n]+")]
    private static partial Regex RuleSeparator();

    [GeneratedRegex("^[A-Ga-g][#b]?$")]
    private static partial Regex PitchClassPattern();
}
