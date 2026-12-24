using System.Text.RegularExpressions;

namespace GuitarProWizard.Core.Batch;

/// <summary>
/// The one order in which songs of a run give way to each other: of songs (and of parts) with the same music, the earlier
/// one in this order is kept. Songs that are no copy come first, then files named like a copy of another song in their
/// folder, then exact copies; inside each group by name.
/// </summary>
public sealed class SongOrder : IComparer<FileReport>
{
    public static readonly SongOrder Instance = new();

    /// <summary>What Windows and browsers add to the name of a second file: " (1)" to " (99)", " - Copy" or " copy".</summary>
    private static readonly Regex CopyEnding = new(@" \([1-9][0-9]?\)$| - Copy$| copy$", RegexOptions.IgnoreCase);

    public int Compare(FileReport? first, FileReport? second)
    {
        int byGroup = GroupOf(first!).CompareTo(GroupOf(second!));
        return byGroup != 0 ? byGroup : string.Compare(first!.RelativePath, second!.RelativePath, StringComparison.OrdinalIgnoreCase);
    }

    private static int GroupOf(FileReport report)
    {
        if (report.ExactCopyOf.Length > 0)
        {
            return 2;
        }

        return report.IsNamedCopy ? 1 : 0;
    }

    /// <summary>True when the folder also holds the song this file name looks like a copy of ("Song (1).gp" next to "Song.gp").</summary>
    public static bool IsNamedLikeCopy(string sourcePath, IEnumerable<string> fileTypes)
    {
        string name = Path.GetFileNameWithoutExtension(sourcePath);
        var ending = CopyEnding.Match(name);
        if (!ending.Success || ending.Index == 0)
        {
            return false;
        }

        string originalName = Path.Combine(Path.GetDirectoryName(sourcePath) ?? "", name[..ending.Index]);
        return fileTypes.Any(type => File.Exists(originalName + type));
    }

    /// <summary>The place of every report in this order, by its index.</summary>
    public static int[] RanksOf(IReadOnlyList<FileReport> reports)
    {
        var ordered = Enumerable.Range(0, reports.Count).OrderBy(index => reports[index], Instance).ToList();
        var ranks = new int[reports.Count];
        for (int rank = 0; rank < ordered.Count; rank++)
        {
            ranks[ordered[rank]] = rank;
        }

        return ranks;
    }
}
