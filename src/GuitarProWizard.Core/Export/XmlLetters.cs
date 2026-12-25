using System.Text;

namespace GuitarProWizard.Core.Export;

/// <summary>The one rule for the letters an XML file can hold; both score writers and the check after a Guitar Pro save use it.</summary>
internal static class XmlLetters
{
    /// <summary>The text with every letter XML cannot hold taken out (a control character in a track name, for example).</summary>
    public static string Clean(string text)
    {
        // Nearly every text is fine, and the text of a song has millions of letters.
        if (!NeedsCleaning(text))
        {
            return text;
        }

        var clean = new StringBuilder(text.Length);
        foreach (var letter in text.EnumerateRunes().Where(IsAllowed))
        {
            clean.Append(letter.ToString());
        }

        return clean.ToString();
    }

    /// <summary>A value of the song or of the file as the check after a save compares it: half of an emoji is read back as nothing or as the replacement letter.</summary>
    public static string ForComparing(string text) => Clean(text).Replace("\uFFFD", "", StringComparison.Ordinal);

    // A half of an emoji is looked at more closely by the letters above.
    private static bool NeedsCleaning(string text)
    {
        foreach (char letter in text)
        {
            if (char.IsSurrogate(letter) || !IsAllowed(new Rune(letter)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAllowed(Rune letter) => letter.Value is 0x9 or 0xA or 0xD or (>= 0x20 and <= 0xFFFD) or >= 0x10000;
}
