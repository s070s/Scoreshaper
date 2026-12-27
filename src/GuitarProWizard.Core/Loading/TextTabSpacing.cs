namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Some programs put an empty line after every line of a text. When no two tab lines of the text stand together, the single empty lines are not
/// part of it; two or more stay the border between two rows.
/// </summary>
internal static class TextTabSpacing
{
    /// <summary>The places of the lines to read, in the order of the text.</summary>
    public static int[] LinesToRead(string[] lines)
    {
        int[] all = [.. Enumerable.Range(0, lines.Length)];
        return IsSpacedOut(lines) ? [.. all.Where(place => !IsSingleEmptyLine(lines, place))] : all;
    }

    private static bool IsSpacedOut(string[] lines)
    {
        bool[] isTab = [.. lines.Select(TextTabReader.IsTabLine)];
        var places = Enumerable.Range(0, lines.Length);
        bool standTogether = places.Skip(1).Any(place => isTab[place] && isTab[place - 1]);
        return !standTogether && places.Skip(2).Any(place => isTab[place] && IsSingleEmptyLine(lines, place - 1) && isTab[place - 2]);
    }

    private static bool IsSingleEmptyLine(string[] lines, int place) =>
        place > 0 && place + 1 < lines.Length && IsEmpty(lines[place]) && !IsEmpty(lines[place - 1]) && !IsEmpty(lines[place + 1]);

    private static bool IsEmpty(string line) => line.Trim().Length == 0;
}
