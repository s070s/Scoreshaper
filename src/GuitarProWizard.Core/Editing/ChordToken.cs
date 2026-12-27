using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// One word of a typed chord list as its parts, so a dialog can build the list from drop-downs: the root as written (a note name such as "C" or "Bb", or a
/// Roman numeral such as "IV" or "bVII", always in capitals; a minor kind writes it small), the chord kind's name (<see cref="ChordQualities"/>), one added
/// interval, a slash bass note (names only) and the inversion. "-" is a bar with no chord. <see cref="Text"/> is the word the chord tools read back.
/// </summary>
public sealed record ChordToken(string Root, string Quality, string Added = ChordQualities.NoAddition, string Bass = "", int Inversion = 0)
{
    /// <summary>The word for a bar with no chord.</summary>
    public const string NoChord = "-";

    private const char DashSeparator = '-';
    private static readonly char[] Separators = [' ', ',', '|', '\t'];

    /// <summary>The token of a bar with no chord.</summary>
    public static ChordToken NoChordToken { get; } = new(NoChord, "");

    /// <summary>What a screen reader calls the row of a chord in a tool window: the setting and the row's place, 1 for the first.</summary>
    public static string RowName(string label, int place) => $"{label} chord {place}";

    /// <summary>What a screen reader calls the button that takes that row off.</summary>
    public static string RemoveRowName(string label, int place) => $"{RowName(label, place)}: take it off";

    /// <summary>The note names a root or slash bass can be (sharps and flats).</summary>
    public static IReadOnlyList<string> NoteNames { get; } = ["C", "C#", "Db", "D", "D#", "Eb", "E", "F", "F#", "Gb", "G", "G#", "Ab", "A", "A#", "Bb", "B"];

    /// <summary>The Roman numerals a root can be (the steps of the key, with the usual borrowed ones).</summary>
    public static IReadOnlyList<string> Numerals { get; } = ["I", "bII", "II", "bIII", "III", "IV", "#IV", "V", "bVI", "VI", "bVII", "VII"];

    public bool IsNoChord => Root == NoChord;

    public bool IsNumeral => Numerals.Contains(Root);

    /// <summary>The chord as the word the chord tools read, such as "Am7", "C(add9)/E", "vii°" or "bVII".</summary>
    public string Text
    {
        get
        {
            if (IsNoChord || ChordQualities.Find(Quality) is not { } quality)
            {
                return NoChord;
            }

            string added = Added == ChordQualities.NoAddition ? "" : $"(add{Added})";
            string inversion = Inversion > 0 ? $"^{Inversion}" : "";
            if (IsNumeral)
            {
                string accidental = Accidental(Root);
                string numeral = Root[accidental.Length..];
                return accidental + (quality.IsMinor ? numeral.ToLowerInvariant() : numeral) + quality.RomanSuffix + added + inversion;
            }

            string bass = Bass.Length > 0 ? $"/{Bass}" : "";
            return Root + quality.Suffix + added + inversion + bass;
        }
    }

    /// <summary>The token a typed word says, or null when the word is not a chord ScoreShaper knows.</summary>
    public static ChordToken? Parse(string word) => BarChords.TokenOf(word);

    /// <summary>The words of a typed chord list: split at spaces, commas and bar lines, or at dashes when there is no other separator ("I-vi-IV-V").</summary>
    public static IReadOnlyList<string> Words(string typed)
    {
        var words = typed.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
        bool isDashed = words.Length == 1 && words[0] != NoChord && words[0].Contains(DashSeparator);
        return [.. isDashed ? words[0].Split(DashSeparator, StringSplitOptions.RemoveEmptyEntries) : words];
    }

    /// <summary>The tokens of a typed chord list, and the words that are no chord.</summary>
    public static List<ChordToken> ParseAll(string typed, out List<string> unknown)
    {
        var tokens = new List<ChordToken>();
        unknown = [];
        foreach (string word in Words(typed))
        {
            if (Parse(word) is { } token)
            {
                tokens.Add(token);
            }
            else
            {
                unknown.Add(word);
            }
        }

        return tokens;
    }

    /// <summary>The chord list written as the text the tools keep: the words with spaces between.</summary>
    public static string Join(IEnumerable<ChordToken> tokens) => string.Join(' ', tokens.Select(token => token.Text));

    private static string Accidental(string root) => root.Length > 0 && root[0] is 'b' or '#' ? root[..1] : "";
}
