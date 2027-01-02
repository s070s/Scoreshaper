namespace GuitarProWizard.Core.Music;

/// <summary>
/// Letters of the Greek and the Cyrillic keyboard that look exactly like Latin ones: a chord E7, a note E2 or the section A typed with such a keyboard on looks right
/// and is meant right.
/// </summary>
public static class LookAlikeLetters
{
    private static readonly Dictionary<char, char> LatinOf = new()
    {
        // Greek capitals.
        ['\u0391'] = 'A',
        ['\u0392'] = 'B',
        ['\u0395'] = 'E',
        ['\u0396'] = 'Z',
        ['\u0397'] = 'H',
        ['\u0399'] = 'I',
        ['\u039A'] = 'K',
        ['\u039C'] = 'M',
        ['\u039D'] = 'N',
        ['\u039F'] = 'O',
        ['\u03A1'] = 'P',
        ['\u03A4'] = 'T',
        ['\u03A5'] = 'Y',
        ['\u03A7'] = 'X',

        // Cyrillic letters.
        ['\u0410'] = 'A',
        ['\u0412'] = 'B',
        ['\u0421'] = 'C',
        ['\u0415'] = 'E',
        ['\u041D'] = 'H',
        ['\u041A'] = 'K',
        ['\u041C'] = 'M',
        ['\u041E'] = 'O',
        ['\u0420'] = 'P',
        ['\u0422'] = 'T',
        ['\u0425'] = 'X',
        ['\u0430'] = 'a',
        ['\u0441'] = 'c',
        ['\u0435'] = 'e',
        ['\u043E'] = 'o',
        ['\u0440'] = 'p',
        ['\u0445'] = 'x',
    };

    /// <summary>The text with each of these letters as the Latin one; every other sign stays.</summary>
    public static string ToLatin(string text) => text.Any(LatinOf.ContainsKey) ? string.Concat(text.Select(letter => LatinOf.GetValueOrDefault(letter, letter))) : text;
}
