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
/// once is never saved again by a later run or by the watch folder. A line stops counting when its file is written over
/// with other music.
/// </summary>
public sealed class PartRegister
{
    public const string IndexFileName = "part-index.tsv";
    private const char Separator = '\t';
    private const int ColumnsPerLine = 4;

    private readonly ConcurrentDictionary<(string Instrument, string Music), (PartOrder Order, string Description)> claims = new();
    private readonly Dictionary<(string Instrument, string Music), IndexEntry> earlierRuns;
    private readonly ILookup<string, IndexEntry> earlierRunsByFile;
    private readonly ConcurrentDictionary<(string Instrument, string Music), bool> outOfDate = new();
    private readonly string outputFolder;

    private PartRegister(string outputFolder, Dictionary<(string Instrument, string Music), IndexEntry> earlierRuns)
    {
        this.outputFolder = outputFolder;
        this.earlierRuns = earlierRuns;
        earlierRunsByFile = earlierRuns.Values.ToLookup(entry => FullPath(entry.RelativeFile), StringComparer.OrdinalIgnoreCase);
    }

    private string FullPath(string file) => Path.GetFullPath(Path.Combine(outputFolder, file));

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
            return new PartRegister(outputFolder, entries);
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

        return new PartRegister(outputFolder, entries);
    }

    /// <summary>The part an earlier run kept with this music, or null. The same part of the same song does not count.</summary>
    public string? EarlierRunOwner(string instrument, string music, string description)
    {
        if (outOfDate.ContainsKey((instrument, music)) || !earlierRuns.TryGetValue((instrument, music), out var entry))
        {
            return null;
        }

        // Capital letters do not make another song: Windows takes "riff.gp" and "Riff.gp" for one file.
        return entry.Description.Equals(description, StringComparison.OrdinalIgnoreCase) ? null : entry.Description;
    }

    /// <summary>The file is written over with this music: a line that says it holds other music no longer counts.</summary>
    public void MarkOverwritten(string path, string instrument, string music)
    {
        foreach (var entry in earlierRunsByFile[Path.GetFullPath(path)].Where(entry => (entry.Instrument, entry.Music) != (instrument, music)))
        {
            outOfDate[(entry.Instrument, entry.Music)] = true;
        }
    }

    /// <summary>The same for every file the run has written (Preview: would write).</summary>
    public void MarkWrittenFiles(IEnumerable<FileReport> reports)
    {
        foreach (var part in reports.SelectMany(report => report.Parts).Where(LibraryChecks.IsWritten))
        {
            foreach (string output in part.Outputs.Where(output => !PartWriter.IsSkippedOutputText(output)))
            {
                MarkOverwritten(output, part.InstrumentKey, part.MusicKey);
            }
        }
    }

    /// <summary>Starts the claims again from the parts that are really written, before songs are processed again.</summary>
    public void ResetClaims(IReadOnlyList<FileReport> reports, int[] songRanks)
    {
        claims.Clear();
        for (int index = 0; index < reports.Count; index++)
        {
            var report = reports[index];
            for (int position = 0; position < report.Parts.Count; position++)
            {
                var part = report.Parts[position];
                if (part.MusicKey.Length > 0 && LibraryChecks.IsWritten(part))
                {
                    string description = Describe(report.RelativePath, part.Group, part.PartNumber);
                    Claim(part.InstrumentKey, part.MusicKey, new PartOrder(songRanks[index], position), description);
                }
            }
        }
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

    /// <summary>
    /// Writes the index again: the lines of earlier runs, without those whose file this run really wrote with other (or,
    /// with "Also across songs" off, unknown) music, plus every part this run kept.
    /// </summary>
    public void Save(string outputFolder, IReadOnlyList<FileReport> reports)
    {
        var written = reports.SelectMany(report => report.Parts.Select(part => (Report: report, Part: part)))
            .Where(entry => entry.Part.Status == FileStatus.Success).ToList();
        var musicByFile = written
            .SelectMany(entry => entry.Part.Outputs.Where(output => !PartWriter.IsSkippedOutputText(output))
                .Select(output => (File: Path.GetFullPath(output), Music: (entry.Part.InstrumentKey, entry.Part.MusicKey))))
            .ToLookup(file => file.File, file => file.Music, StringComparer.OrdinalIgnoreCase);
        var entries = earlierRuns.Values
            .Where(entry => musicByFile[FullPath(entry.RelativeFile)].All(music => music == (entry.Instrument, entry.Music)))
            .Where(entry => File.Exists(FullPath(entry.RelativeFile)))
            .ToDictionary(entry => (entry.Instrument, entry.Music));
        foreach (var (report, part) in written.Where(entry => entry.Part.MusicKey.Length > 0))
        {
            string? file = LibraryChecks.FirstSavedFile(part);
            if (file == null)
            {
                continue;
            }

            string relativeFile = Path.GetRelativePath(outputFolder, file);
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
