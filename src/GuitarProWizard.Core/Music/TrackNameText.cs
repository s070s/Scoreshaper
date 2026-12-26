using System.Text;

namespace GuitarProWizard.Core.Music;

/// <summary>
/// Compares a track name written down earlier (in a track rule or a remembered setting) with the name of a track. Versions up to
/// 2.10.0 read letters outside the English alphabet as broken signs, so a written name may hold one of those old spellings.
/// </summary>
public static class TrackNameText
{
    private const char NoBreakSpace = '\u00A0';
    private const char BrokenSign = '\uFFFD';
    private const char QuestionMark = '?';
    private const int LastPlainLetter = 127;

    /// <summary>True when the quoted text is in the track name (any case) without cutting a number in two: "Guitar 1" is not in "Guitar 10".</summary>
    public static bool IsIn(string quotedText, string trackName) => Fits(quotedText, trackName, HoldsWholeNumbers);

    private static bool HoldsWholeNumbers(string name, string text)
    {
        int start = name.IndexOf(text, StringComparison.OrdinalIgnoreCase);
        while (start >= 0)
        {
            int end = start + text.Length;
            bool cutsAtStart = start > 0 && char.IsDigit(text[0]) && char.IsDigit(name[start - 1]);
            bool cutsAtEnd = end < name.Length && char.IsDigit(text[^1]) && char.IsDigit(name[end]);
            if (!cutsAtStart && !cutsAtEnd)
            {
                return true;
            }

            start = name.IndexOf(text, start + 1, StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    /// <summary>True when the written name is the track name (any case).</summary>
    public static bool IsSame(string writtenName, string trackName) =>
        Fits(writtenName, trackName, (name, text) => string.Equals(name, text, StringComparison.OrdinalIgnoreCase));

    private static bool Fits(string written, string trackName, Func<string, string, bool> fits)
    {
        string text = written.Replace(NoBreakSpace, ' ');
        string name = trackName.Replace(NoBreakSpace, ' ');
        if (fits(name, text))
        {
            return true;
        }

        bool mayBeAnOldSpelling = text.Contains(BrokenSign) || text.Contains(QuestionMark);
        return mayBeAnOldSpelling && OldSpellings(name).Any(spelling => fits(spelling, text));
    }

    /// <summary>The name as older versions read it from old Guitar Pro files and from MIDI files in a Windows alphabet or in UTF-8.</summary>
    private static IEnumerable<string> OldSpellings(string name)
    {
        yield return Respelled(name, _ => BrokenSign.ToString());
        yield return Respelled(name, _ => QuestionMark.ToString());
        yield return Respelled(name, letter => new string(QuestionMark, letter.Utf8SequenceLength));
    }

    private static string Respelled(string name, Func<Rune, string> broken) =>
        string.Concat(name.EnumerateRunes().Select(letter => letter.Value > LastPlainLetter ? broken(letter) : letter.ToString()));
}
