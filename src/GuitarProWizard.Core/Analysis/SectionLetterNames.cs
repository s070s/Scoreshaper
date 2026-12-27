using System.Text.RegularExpressions;

namespace GuitarProWizard.Core.Analysis;

/// <summary>The letter a song's own section name takes, so no other section is given the same one.</summary>
public static partial class SectionLetterNames
{
    /// <summary>
    /// "A", "[A]", "A1", "A'", "Section A: Intro", "A - part 1" and "A 82 bpm" take A; after the letter and a blank only a digit, a
    /// bracket or a hyphen may stand, so "A Living Reflection" and "Verse A" take none. "" when the name takes no letter.
    /// </summary>
    public static string LetterIn(string? name)
    {
        var match = LetterName().Match(name ?? "");
        return match.Success ? match.Groups[1].Value.ToUpperInvariant() : "";
    }

    [GeneratedRegex(@"^[\s\[\(\{<]*(?:(?:section|part)\s+)?[\[\(\{<]*([A-Z])(?:$|[\d'’:./\-\]\)\}>]|\s+(?:$|[\d\[\]\(\)\{\}<>\-]))",
        RegexOptions.IgnoreCase)]
    private static partial Regex LetterName();
}
