using System.Text.RegularExpressions;

namespace GuitarProWizard.Core.Pitch;

/// <summary>Moves chord names such as "Am7", "F#m7b5" or "C/G" by semitones; other text ("N.C.", "Bridge") stays as it is.</summary>
public static partial class ChordNames
{
    private static readonly Dictionary<char, int> LetterPitchClasses = new()
    {
        ['C'] = 0,
        ['D'] = 2,
        ['E'] = 4,
        ['F'] = 5,
        ['G'] = 7,
        ['A'] = 9,
        ['B'] = 11,
    };

    // Root, the chord's kind (only usual chord words and signs, so "Bridge" is not read as a B chord), optional bass.
    // A "/" before a number belongs to the kind ("C6/9"); before a note it starts the bass.
    [GeneratedRegex(@"^([A-G])([#b]?)((?:maj|min|dim|aug|sus|add|alt|omit|no|Maj|Min|Dim|Aug|Sus|Add|m|M|/[#b]?[0-9]+|[0-9#b+\-°øΔ^()o,. ])*)(?:/([A-G])([#b]?))?$")]
    private static partial Regex ChordPattern();

    private const char PrintedFlat = '♭';
    private const char PrintedSharp = '♯';

    /// <summary>The name with the printed flat and sharp signs as the typed b and #, which the chord patterns know.</summary>
    internal static string WithTypedSigns(string name) => name.Replace(PrintedFlat, 'b').Replace(PrintedSharp, '#');

    /// <summary>The pitch class (C = 0) of the chord's root, or null for text that is no chord name.</summary>
    public static int? RootClass(string? name)
    {
        var match = ChordPattern().Match(WithTypedSigns(name ?? "").Trim());
        return match.Success ? PitchClassOf(match.Groups[1].Value, match.Groups[2].Value) : null;
    }

    /// <param name="useFlats">Spell new notes with flats (true), sharps (false), or like the old name (null).</param>
    public static string Transpose(string? name, int semitones, bool? useFlats)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return name ?? "";
        }

        string typed = WithTypedSigns(name);
        var match = ChordPattern().Match(typed.Trim());
        if (!match.Success)
        {
            return name;
        }

        string moved = Moved(match, semitones, useFlats);
        // A name that was written with the printed signs keeps them. No chord word holds a "b" or "#" of its own.
        return typed == name ? moved : moved.Replace('b', PrintedFlat).Replace('#', PrintedSharp);
    }

    private static string Moved(Match match, int semitones, bool? useFlats)
    {
        bool flats = useFlats ?? (match.Groups[2].Value == "b" || match.Groups[5].Value == "b");
        string root = MovedNote(match.Groups[1].Value, match.Groups[2].Value, semitones, flats);
        string kind = match.Groups[3].Value;
        if (!match.Groups[4].Success)
        {
            return root + kind;
        }

        string bass = MovedNote(match.Groups[4].Value, match.Groups[5].Value, semitones, flats);
        return $"{root}{kind}/{bass}";
    }

    private static string MovedNote(string letter, string accidental, int semitones, bool useFlats)
    {
        return KeyNames.PitchClassName(PitchClassOf(letter, accidental) + semitones, useFlats);
    }

    private static int PitchClassOf(string letter, string accidental) =>
        LetterPitchClasses[letter[0]] + (accidental == "#" ? 1 : accidental == "b" ? -1 : 0);
}
