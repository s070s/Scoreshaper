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

    /// <summary>The count, its noun and the verb that agrees with it: "1 note moves", "3 notes move".</summary>
    public static string Of(int count, string noun, string verbForOne, string verbForMany) => $"{Of(count, noun)} {(count == 1 ? verbForOne : verbForMany)}";
}
