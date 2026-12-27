using System.Globalization;

namespace GuitarProWizard.Core.Library;

/// <summary>
/// How names meant for people are searched and put in order in the lists on screen: case and accents do not count. Never for
/// comparing paths or for the order a run works through.
/// </summary>
public static class ShownText
{
    private const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    /// <summary>Path by path, folder by folder, so the songs of one folder stay together; 2 stands before 10.</summary>
    public static IComparer<string> Order { get; } = Comparer<string>.Create(ComparePaths);

    public static bool Contains(string text, string search) => CultureInfo.InvariantCulture.CompareInfo.IndexOf(text, search, Loose) >= 0;

    private static int ComparePaths(string first, string second)
    {
        string[] firstNames = first.Split('\\', '/');
        string[] secondNames = second.Split('\\', '/');
        for (int index = 0; index < Math.Min(firstNames.Length, secondNames.Length); index++)
        {
            int order = CultureInfo.InvariantCulture.CompareInfo.Compare(firstNames[index], secondNames[index], Loose | CompareOptions.NumericOrdering);
            if (order != 0)
            {
                return order;
            }
        }

        // Names that count as equal ("01" and "1") still have one fixed order, so no two become one key.
        int depth = firstNames.Length.CompareTo(secondNames.Length);
        return depth != 0 ? depth : StringComparer.OrdinalIgnoreCase.Compare(first, second);
    }
}
