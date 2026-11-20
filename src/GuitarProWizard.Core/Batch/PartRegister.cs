using System.Collections.Concurrent;

namespace GuitarProWizard.Core.Batch;

/// <summary>Where a part comes in the run: songs in report order, then the song's parts in report order.</summary>
public readonly record struct PartOrder(int Song, int Position)
{
    public bool IsBefore(PartOrder other) => Song != other.Song ? Song < other.Song : Position < other.Position;
}

/// <summary>
/// "Also across songs" while songs are worked on in parallel. It remembers, for every part music, the earliest part
/// that claimed it, so a later part with the same music is not written at all (the check after the run settles the
/// rest), and the parts kept by earlier runs into the same save folder (the part index in _reports), so a riff saved
/// once is never saved again by a later run or by the watch folder.
/// </summary>
public sealed class PartRegister
{
    public const string IndexFileName = "part-index.tsv";
    private const char Separator = '\t';
    private const int ColumnsPerLine = 4;

    private readonly ConcurrentDictionary<(string Instrument, string Music), (PartOrder Order, string Description)> claims = new();
    private readonly Dictionary<(string Instrument, string Music), IndexEntry> earlierRuns;

    private PartRegister(Dictionary<(string Instrument, string Music), IndexEntry> earlierRuns)
    {
        this.earlierRuns = earlierRuns;
    }

    /// <summary>One line of the part index: a kept part, how to name it, and its first file (relative to the save folder).</summary>
    private sealed record IndexEntry(string Instrument, string Music, string Description, string RelativeFile);

    public static string IndexPath(string outputFolder) => Path.Combine(outputFolder, ReportWriter.ReportsFolderName, IndexFileName);

    /// <summary>How reports and messages name a part, for example "Song.gp · Guitar 1 Part 12".</summary>
    public static string Describe(string relativePath, string group, int partNumber)
    {
        string groupText = group.Length > 0 ? $"{group} " : "";
        return $"{relativePath} · {groupText}Part {partNumber}";
    }

    /// <summary>Reads the parts kept by earlier runs; entries whose file was deleted since are forgotten.</summary>
    public static PartRegister Load(string outputFolder)
    {
        var entries = new Dictionary<(string Instrument, string Music), IndexEntry>();
        string path = IndexPath(outputFolder);
        if (!File.Exists(path))
        {
            return new PartRegister(entries);
        }

        foreach (string line in File.ReadAllLines(path))
        {
            string[] columns = line.Split(Separator);
            bool fileStillThere = columns.Length == ColumnsPerLine && File.Exists(Path.Combine(outputFolder, columns[3]));
            if (fileStillThere)
            {
                entries[(columns[0], columns[1])] = new IndexEntry(columns[0], columns[1], columns[2], columns[3]);
            }
        }

        return new PartRegister(entries);
    }

    /// <summary>The part an earlier run kept with this music, or null. The same part of the same song does not count.</summary>
    public string? EarlierRunOwner(string instrument, string music, string description)
    {
        bool found = earlierRuns.TryGetValue((instrument, music), out var entry);
        return found && entry!.Description != description ? entry.Description : null;
    }

    /// <summary>The name of the file an earlier run kept for this music, or "" when there is none.</summary>
    public string EarlierRunFileName(string instrument, string music) =>
        earlierRuns.TryGetValue((instrument, music), out var entry) ? Path.GetFileName(entry.RelativeFile) : "";

    /// <summary>
    /// Claims the music for this part. Returns the part that claimed it earlier in run order (this part is then not
    /// written), or null when this part is the earliest so far and should be written.
    /// </summary>
    public string? Claim(string instrument, string music, PartOrder order, string description)
    {
        var mine = (order, description);
        var owner = claims.AddOrUpdate((instrument, music), mine, (_, earlier) => order.IsBefore(earlier.Order) ? mine : earlier);
        return owner.Order.IsBefore(order) ? owner.Description : null;
    }

    /// <summary>Writes the index again: the still-valid entries of earlier runs plus every part this run kept.</summary>
    public void Save(string outputFolder, IEnumerable<FileReport> reports)
    {
        var entries = new Dictionary<(string Instrument, string Music), IndexEntry>(earlierRuns);
        var kept = reports.SelectMany(report => report.Parts.Select(part => (Report: report, Part: part)))
            .Where(entry => entry.Part.Status == FileStatus.Success && entry.Part.MusicKey.Length > 0 && entry.Part.Outputs.Count > 0);
        foreach (var (report, part) in kept)
        {
            string relativeFile = Path.GetRelativePath(outputFolder, part.Outputs[0]);
            string description = Describe(report.RelativePath, part.Group, part.PartNumber);
            entries.TryAdd((part.InstrumentKey, part.MusicKey), new IndexEntry(part.InstrumentKey, part.MusicKey, description, relativeFile));
        }

        string path = IndexPath(outputFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var lines = entries.Values.OrderBy(entry => entry.RelativeFile, StringComparer.OrdinalIgnoreCase)
            .Select(entry => string.Join(Separator, entry.Instrument, entry.Music, entry.Description, entry.RelativeFile));
        File.WriteAllLines(path, lines);
    }
}
