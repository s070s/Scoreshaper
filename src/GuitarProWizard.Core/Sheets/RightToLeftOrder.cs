using System.Globalization;

namespace GuitarProWizard.Core.Sheets;

/// <summary>
/// Puts Hebrew into the order for the eye: the stretch from the first to the last Hebrew letter is turned round as a whole, so the word order turns
/// too. Numbers and Latin words inside it keep their own order, and a vowel sign stays with its letter. Other text is not touched.
/// </summary>
internal static class RightToLeftOrder
{
    public static string ForTheEye(string text)
    {
        if (!text.Any(IsHebrewLetter))
        {
            return text;
        }

        var letters = LettersOf(text);
        int first = letters.FindIndex(IsHebrew);
        int last = letters.FindLastIndex(IsHebrew);
        var pieces = PiecesOf(letters.GetRange(first, last - first + 1));
        pieces.Reverse();
        var shown = letters.Take(first).Concat(pieces.Select(Mirrored)).Concat(letters.Skip(last + 1));
        return string.Concat(shown);
    }

    private static bool IsHebrewLetter(char letter) =>
        letter is (>= '\u05D0' and <= '\u05EA') or (>= '\u05EF' and <= '\u05F2') or (>= '\uFB1D' and <= '\uFB4F');

    private static bool IsHebrew(string letter) => letter.Any(IsHebrewLetter);

    private static bool IsLeftToRight(string letter) => char.IsLetterOrDigit(letter, 0) && !IsHebrew(letter);

    /// <summary>The letters of the text, each with the signs that belong to it.</summary>
    private static List<string> LettersOf(string text)
    {
        var letters = new List<string>();
        var reader = StringInfo.GetTextElementEnumerator(text);
        while (reader.MoveNext())
        {
            letters.Add(reader.GetTextElement());
        }

        return letters;
    }

    /// <summary>The pieces that change places: each Hebrew letter or sign by itself, Latin words and numbers together with what stands between them.</summary>
    private static List<string> PiecesOf(List<string> letters)
    {
        var pieces = new List<string>();
        int start = 0;
        while (start < letters.Count)
        {
            int end = IsLeftToRight(letters[start]) ? EndOfLeftToRight(letters, start) : start;
            pieces.Add(string.Concat(letters.GetRange(start, end - start + 1)));
            start = end + 1;
        }

        return pieces;
    }

    private static int EndOfLeftToRight(List<string> letters, int start)
    {
        int end = start;
        for (int index = start + 1; index < letters.Count && !IsHebrew(letters[index]); index++)
        {
            end = IsLeftToRight(letters[index]) ? index : end;
        }

        return end;
    }

    private static string Mirrored(string piece) => piece switch
    {
        "(" => ")",
        ")" => "(",
        "[" => "]",
        "]" => "[",
        "{" => "}",
        "}" => "{",
        "<" => ">",
        ">" => "<",
        _ => piece,
    };
}
