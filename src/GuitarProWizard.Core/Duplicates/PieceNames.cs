using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Duplicates;

/// <summary>
/// Every N beats: names pieces of bars by the bars and beats they hold. "labels" holds one entry for each piece of the
/// cut song ("beats 3-4"; "" = a whole bar).
/// </summary>
internal static class PieceNames
{
    /// <summary>"bar 1", "bar 5 (beats 1-2)" or "bar 1 (beats 3-4) to bar 2 (beats 1-2)"; several stretches are listed.</summary>
    public static string Describe(IReadOnlyList<int> pieces, Func<int, int> toOriginal, IReadOnlyList<string> labels)
    {
        var stretches = StretchesOf(pieces);
        if (stretches.All(stretch => HoldsWholeBars(stretch, labels)))
        {
            return Bars(pieces, toOriginal);
        }

        return string.Join(", ", stretches.Select(stretch => NameStretch(stretch, toOriginal, labels)));
    }

    /// <summary>The pieces in order, split where one does not follow the one before it.</summary>
    private static List<List<int>> StretchesOf(IReadOnlyList<int> pieces)
    {
        var stretches = new List<List<int>>();
        foreach (int piece in pieces)
        {
            if (stretches.Count == 0 || stretches[^1][^1] + 1 != piece)
            {
                stretches.Add([]);
            }

            stretches[^1].Add(piece);
        }

        return stretches;
    }

    private static string NameStretch(List<int> stretch, Func<int, int> toOriginal, IReadOnlyList<string> labels)
    {
        if (HoldsWholeBars(stretch, labels))
        {
            return Bars(stretch, toOriginal);
        }

        int first = stretch[0];
        int last = stretch[^1];
        bool isInOneBar = stretch.Skip(1).All(piece => !StartsBar(labels[piece]));
        if (isInOneBar)
        {
            return $"bar {toOriginal(first) + 1} ({Beats(labels[first], labels[last])})";
        }

        return $"{Place(first, toOriginal, labels)} to {Place(last, toOriginal, labels)}";
    }

    private static bool HoldsWholeBars(List<int> stretch, IReadOnlyList<string> labels)
    {
        int next = stretch[^1] + 1;
        return StartsBar(labels[stretch[0]]) && (next == labels.Count || StartsBar(labels[next]));
    }

    private static bool StartsBar(string label) =>
        label.Length == 0 || label == "beat 1" || label.StartsWith("beats 1-", StringComparison.Ordinal);

    private static string Bars(IReadOnlyList<int> pieces, Func<int, int> toOriginal) =>
        BarRanges.Describe(pieces.Select(toOriginal).Distinct().Order().ToList());

    private static string Place(int piece, Func<int, int> toOriginal, IReadOnlyList<string> labels)
    {
        string bar = $"bar {toOriginal(piece) + 1}";
        return labels[piece].Length == 0 ? bar : $"{bar} ({labels[piece]})";
    }

    /// <summary>The beats from the start of the first label to the end of the last one.</summary>
    private static string Beats(string firstLabel, string lastLabel)
    {
        if (firstLabel == lastLabel)
        {
            return firstLabel;
        }

        string from = firstLabel.Split(' ')[1].Split('-')[0];
        string to = lastLabel.Split(' ')[1].Split('-')[^1];
        return $"beats {from}-{to}";
    }
}
