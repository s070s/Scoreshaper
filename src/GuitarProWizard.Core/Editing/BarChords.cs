using System.Text.RegularExpressions;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The chord of each bar, for the generators that follow the harmony: read from a typed progression (chord names such as "Am F C G", one chord for each
/// bar, repeating when the bars outnumber the chords; "-" is no chord) or, when nothing is typed, from the chord names written above the song's beats (the
/// first one in each bar; the chosen track first, then the others). A bar with no chord, and a name that is not a chord, give null; the names that are
/// not chords are listed.
/// </summary>
public static partial class BarChords
{
    private const string NoChordWord = "-";
    private const int OctaveForParsing = 4;

    // Short names that players write for a chord kind; the longer names come from the chord kinds' own suffixes.
    private static readonly (string Written, string Quality)[] Aliases =
        [("min", "Minor"), ("-", "Minor"), ("M7", "Major 7"), ("Δ", "Major 7"), ("°", "Diminished"), ("ø", "Half-diminished 7")];

    [GeneratedRegex(@"^([A-G][#b]?)(.*?)(?:/([A-G][#b]?))?$", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    /// <summary>The chord a name such as "Am7", "F#m7b5" or "C/E" says, or null when it is not a chord ScoreShaper knows.</summary>
    public static ChordSpec? Parse(string? name)
    {
        var match = NamePattern().Match((name ?? "").Trim());
        if (!match.Success || !TryPitchClass(match.Groups[1].Value, out int root))
        {
            return null;
        }

        string suffix = match.Groups[2].Value.Trim();
        var quality = ChordQualities.All.FirstOrDefault(kind => kind.Suffix == suffix)
            ?? ChordQualities.Find(Aliases.FirstOrDefault(alias => alias.Written == suffix).Quality);
        if (quality is null)
        {
            return null;
        }

        int? bass = match.Groups[3].Success && TryPitchClass(match.Groups[3].Value, out int bassClass) ? bassClass : null;
        return new ChordSpec(root, quality) { Bass = bass };
    }

    /// <summary>
    /// The chord of each of <paramref name="count"/> bars from <paramref name="firstBar"/> of <paramref name="staff"/>'s track. <paramref name="unknown"/> gets a
    /// sentence part for each name that is not a chord.
    /// </summary>
    public static List<ChordSpec?> Read(Score score, Staff staff, int firstBar, int count, string typed, List<string> unknown)
    {
        var tokens = typed.Split([' ', ',', '|', '\t'], StringSplitOptions.RemoveEmptyEntries);
        var chords = new List<ChordSpec?>();
        for (int offset = 0; offset < count; offset++)
        {
            string? name = tokens.Length > 0 ? tokens[offset % tokens.Length] : NameInBar(score, staff, firstBar + offset);
            var chord = name is null || name == NoChordWord ? null : Parse(name);
            if (name is not null && name != NoChordWord && chord is null)
            {
                unknown.Add($"{name} (bar {firstBar + offset + 1})");
            }

            chords.Add(chord);
        }

        return chords;
    }

    /// <summary>The name of the first chord written above a beat of the bar, in the chosen track or else any other, or null when the bar has none.</summary>
    private static string? NameInBar(Score score, Staff staff, int barIndex)
    {
        var staves = new[] { staff }.Concat(score.Tracks.SelectMany(track => track.Staves).Where(other => other != staff));
        foreach (var candidate in staves.Where(candidate => barIndex < candidate.Bars.Count))
        {
            var beats = candidate.Bars[barIndex].Voices.SelectMany(voice => voice.Beats).OrderBy(beat => beat.DisplayStart);
            foreach (var beat in beats.Where(beat => !string.IsNullOrEmpty(beat.ChordId) && candidate.Chords?.Has(beat.ChordId!) == true))
            {
                string name = candidate.Chords!.Get(beat.ChordId!)?.Name ?? "";
                if (name.Trim().Length > 0)
                {
                    return name.Trim();
                }
            }
        }

        return null;
    }

    private static bool TryPitchClass(string note, out int pitchClass)
    {
        bool isNote = NoteNames.TryParse(note + OctaveForParsing, out int pitch);
        pitchClass = KeyNames.Modulo(pitch, MusicLimits.SemitonesPerOctave);
        return isNote;
    }
}
