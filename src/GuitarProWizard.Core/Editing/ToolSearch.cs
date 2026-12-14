namespace GuitarProWizard.Core.Editing;

/// <summary>
/// "Find a tool" (Ctrl+Q): the tools whose name, group or key words hold every typed word, best first. A tool whose name starts
/// with the text comes first, then names whose words start with the typed words, then names that hold them anywhere, then tools
/// found only by their group or their key words. Within a rank the tools keep the order of the Tools menu.
/// </summary>
public static class ToolSearch
{
    private const int NameStartsWithText = 0;
    private const int NameWordsStart = 1;
    private const int NameHoldsWords = 2;
    private const int FoundElsewhere = 3;

    private static readonly char[] WordBreaks = [' ', '-', '/', '(', ')', '.', ','];

    /// <summary>The tools that match the text, best first; every tool, in menu order, when the text is empty.</summary>
    public static IReadOnlyList<EditorTool> Find(ToolRegistry tools, string text)
    {
        string query = Clean(text);
        if (query.Length == 0)
        {
            return tools.All;
        }

        var queryWords = WordsOf(query);
        return tools.All
            .Select((tool, index) => (Tool: tool, Index: index, Rank: RankOf(tool, query, queryWords)))
            .Where(found => found.Rank is not null)
            .OrderBy(found => found.Rank)
            .ThenBy(found => found.Index)
            .Select(found => found.Tool)
            .ToList();
    }

    /// <summary>The rank of a tool for the text (lower is better), or null when one of the typed words is nowhere in it.</summary>
    private static int? RankOf(EditorTool tool, string query, IReadOnlyList<string> queryWords)
    {
        string name = Clean(tool.Label);
        if (name.StartsWith(query, StringComparison.Ordinal))
        {
            return NameStartsWithText;
        }

        var nameWords = WordsOf(name);
        if (queryWords.All(word => nameWords.Any(nameWord => nameWord.StartsWith(word, StringComparison.Ordinal))))
        {
            return NameWordsStart;
        }

        if (queryWords.All(word => name.Contains(word, StringComparison.Ordinal)))
        {
            return NameHoldsWords;
        }

        string everything = string.Join(' ', name, Clean(tool.Group), Clean(tool.Key.Words));
        return queryWords.All(word => everything.Contains(word, StringComparison.Ordinal)) ? FoundElsewhere : null;
    }

    /// <summary>Lower case, no "..." and no spaces at the ends: "Transpose diatonically..." and "transpose diatonically" are the same.</summary>
    private static string Clean(string text) => text.Replace("...", "", StringComparison.Ordinal).Replace('…', ' ').Trim().ToLowerInvariant();

    private static List<string> WordsOf(string text) => [.. text.Split(WordBreaks, StringSplitOptions.RemoveEmptyEntries)];
}
