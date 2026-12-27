namespace GuitarProWizard.Core.Music;

/// <summary>Cuts names to a length without leaving half of a sign that takes two places, such as an emoji.</summary>
public static class TextCut
{
    /// <summary>The first <paramref name="length"/> places of the text, one less when the last one would be the first half of a pair.</summary>
    public static string At(string text, int length)
    {
        if (text.Length <= length)
        {
            return text;
        }

        return text[..(SplitsPair(text, length) ? length - 1 : length)];
    }

    /// <summary>True when a cut after <paramref name="length"/> places would fall between the two halves of a sign.</summary>
    public static bool SplitsPair(string text, int length) => length > 0 && char.IsHighSurrogate(text[length - 1]);
}
