namespace GuitarProWizard.Core.Music;

/// <summary>Formats 0-based bar lists as 1-based ranges: "1-8, 13-16".</summary>
public static class BarRanges
{
    public static string Format(IReadOnlyList<int> bars)
    {
        var ranges = new List<string>();
        int index = 0;
        while (index < bars.Count)
        {
            int start = bars[index];
            int end = start;
            while (index + 1 < bars.Count && bars[index + 1] == end + 1)
            {
                index++;
                end++;
            }

            ranges.Add(start == end ? $"{start + 1}" : $"{start + 1}-{end + 1}");
            index++;
        }

        return string.Join(", ", ranges);
    }

    /// <summary>
    /// The word in front of bars that are written already, such as "5", "5-8" or "1 (beats 3-4)": "bar" for one bar, else "bars".
    /// </summary>
    public static string InWords(string formatted)
    {
        // A label in brackets (pickup, beats) has numbers of its own.
        string numbers = formatted.Split(" (")[0];
        string word = numbers.AsSpan().ContainsAny('-', ',') ? "bars" : "bar";
        return $"{word} {formatted}";
    }

    /// <summary>"bar 5", "bars 9-12" or "bars 9-10, 14-15".</summary>
    public static string Describe(IReadOnlyList<int> bars)
    {
        string word = bars.Count == 1 ? "bar" : "bars";
        return $"{word} {Format(bars)}";
    }
}
