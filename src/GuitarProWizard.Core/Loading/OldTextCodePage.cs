using System.Text;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Old files do not say which alphabet their texts use. The Windows code page of the PC is right for texts in the language of
/// the PC only, so the result is checked once for the whole song and read as Western when it mixes alphabets inside words.
/// </summary>
public static class OldTextCodePage
{
    public const int Western = 1252;
    private const int Utf8 = 65001;
    /// <summary>A single letter is no word: the French "à" and the sign "º" become one Greek letter each.</summary>
    private const int ShortestWholeWord = 2;

    // .NET knows the Windows code pages only after this registration; alphaTab asks for them by name.
    static OldTextCodePage() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>The Windows code page of this PC.</summary>
    public static int OfThisPc => Encoding.GetEncoding(0).CodePage;

    /// <summary>The name alphaTab's reader needs for a code page.</summary>
    public static string NameOf(int codePage) => Encoding.GetEncoding(codePage).WebName;

    /// <summary>The alphabet of this name, the Windows ones included; null when .NET knows none by it.</summary>
    public static Encoding? Named(string name)
    {
        try
        {
            return Encoding.GetEncoding(name);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>UTF-8 cannot be the alphabet of an old file, so a PC that uses it reads such a file as Western.</summary>
    public static int ToTryFirst(int pcCodePage) => pcCodePage == Utf8 ? Western : pcCodePage;

    /// <summary>A name of a MIDI file: UTF-8 when the bytes are valid UTF-8, else the Windows code page of the PC.</summary>
    public static string Decode(byte[] bytes, int pcCodePage)
    {
        bool isUtf8 = System.Text.Unicode.Utf8.IsValid(bytes);
        var encoding = isUtf8 ? Encoding.UTF8 : Encoding.GetEncoding(ToTryFirst(pcCodePage));
        return encoding.GetString(bytes);
    }

    /// <summary>
    /// False when words mix A to Z with another alphabet at least as often as whole words are written in that alphabet:
    /// the texts are then Western ones read with the wrong code page.
    /// </summary>
    public static bool SuitsTheTexts(IEnumerable<string> texts)
    {
        var words = texts.SelectMany(WordsOf).ToList();
        int mixed = words.Count(word => word.Any(char.IsAsciiLetter) && word.Any(IsOfAnotherAlphabet));
        int whole = words.Count(word => word.Length >= ShortestWholeWord && word.All(IsOfAnotherAlphabet));
        return mixed == 0 || mixed < whole;
    }

    private static IEnumerable<string> WordsOf(string text) =>
        new string(text.Select(character => char.IsLetter(character) ? character : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Greek, Cyrillic, Hebrew or Arabic.</summary>
    private static bool IsOfAnotherAlphabet(char letter) =>
        letter is >= '\u0370' and <= '\u04FF' or >= '\u0590' and <= '\u06FF';
}
