using System.Globalization;

namespace GuitarProWizard.Core.Music;

/// <summary>
/// The one place that writes a count with its noun and, when given, its verb: Counts.Of(1, "note", "moves", "move") is "1 note moves",
/// Counts.Of(3, "note") is "3 notes". Sentences use it so a count of one never keeps a plural noun ("1 notes").
/// </summary>
public static class Counts
{
    /// <summary>The count and its noun: "1 note", "3 notes", "1,162 notes" (the plural adds s).</summary>
    public static string Of(int count, string noun) => count == 1 ? $"1 {noun}" : string.Create(CultureInfo.InvariantCulture, $"{count:N0} {noun}s");

    /// <summary>The items as a list in words: "a", "a and b", "a, b and c"; "" for none.</summary>
    public static string Listed(IReadOnlyList<string> items) =>
        items.Count <= 1 ? string.Join("", items) : $"{string.Join(", ", items.Take(items.Count - 1))} and {items[^1]}";

    /// <summary>The word with "a" or "an" before it, by its first letter; a number at the start goes by how it is read ("an 11:8", "an 80").</summary>
    public static string WithArticle(string word)
    {
        string number = string.Concat(word.TakeWhile(char.IsAsciiDigit));
        bool startsWithVowelSound = number.Length > 0 ? IsReadWithAVowel(number) : word.Length > 0 && "AEIOUaeiou".Contains(word[0]);
        return startsWithVowelSound ? $"an {word}" : $"a {word}";
    }

    // Eight, eleven, eighteen and eighty to eighty-nine.
    private static bool IsReadWithAVowel(string number) => number is "8" or "11" or "18" || (number.Length == 2 && number[0] == '8');

    /// <summary>
    /// A drum's name inside a sentence, with "a" or "an": the usual name of the drum in small letters ("an open hi-hat"); another name, such as one the
    /// musician typed in the Kit map, keeps its own letters.
    /// </summary>
    public static string DrumWithArticle(string name, string usualName) => WithArticle(name == usualName ? name.ToLowerInvariant() : name);

    /// <summary>The count, its noun and the verb that agrees with it: "1 note moves", "3 notes move".</summary>
    public static string Of(int count, string noun, string verbForOne, string verbForMany) => $"{Of(count, noun)} {(count == 1 ? verbForOne : verbForMany)}";
}
