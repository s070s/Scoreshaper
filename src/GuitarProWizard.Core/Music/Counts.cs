namespace GuitarProWizard.Core.Music;

/// <summary>
/// The one place that writes a count with its noun and, when given, its verb: Counts.Of(1, "note", "moves", "move") is "1 note moves",
/// Counts.Of(3, "note") is "3 notes". Sentences use it so a count of one never keeps a plural noun ("1 notes").
/// </summary>
public static class Counts
{
    /// <summary>The count and its noun: "1 note", "3 notes" (the plural adds s).</summary>
    public static string Of(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    /// <summary>The items as a list in words: "a", "a and b", "a, b and c"; "" for none.</summary>
    public static string Listed(IReadOnlyList<string> items) =>
        items.Count <= 1 ? string.Join("", items) : $"{string.Join(", ", items.Take(items.Count - 1))} and {items[^1]}";

    /// <summary>The word with "a" or "an" before it, by its first letter.</summary>
    public static string WithArticle(string word) => word.Length > 0 && "AEIOUaeiou".Contains(word[0]) ? $"an {word}" : $"a {word}";

    /// <summary>
    /// A drum's name inside a sentence, with "a" or "an": the usual name of the drum in small letters ("an open hi-hat"); another name, such as one the
    /// musician typed in the Kit map, keeps its own letters.
    /// </summary>
    public static string DrumWithArticle(string name, string usualName) => WithArticle(name == usualName ? name.ToLowerInvariant() : name);

    /// <summary>The count, its noun and the verb that agrees with it: "1 note moves", "3 notes move".</summary>
    public static string Of(int count, string noun, string verbForOne, string verbForMany) => $"{Of(count, noun)} {(count == 1 ? verbForOne : verbForMany)}";
}
