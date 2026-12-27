using System.Globalization;
using System.Text;
using GuitarProWizard.Core.Library;

namespace GuitarProWizard.Core.Batch;

/// <summary>Told about every file right after it got its final name; bars as in the report ("" for a song's PDF).</summary>
public delegate void NoteWritten(string path, byte[] bytes, string bars);

/// <summary>One line of the list of written files: what a file was like right after ScoreShaper wrote it.</summary>
/// <param name="Path">The file's path inside the save folder.</param>
/// <param name="SongsFolder">The songs folder of the run.</param>
/// <param name="Song">The song's path inside the songs folder.</param>
/// <param name="Sum">The first letters of the SHA-256 of the written bytes.</param>
/// <param name="Bars">The part's bars, as the Bars column of report.csv has them.</param>
public sealed record WrittenFile(string Path, string SongsFolder, string Song, DateTime ChangedUtc, long Size, string Sum, string Bars)
{
    private const int SumLetters = 16;
    private const int CellCount = 7;

    /// <summary>The name the run gave the song's results; "" in a list made before the list held it.</summary>
    public string SongName { get; init; } = "";

    public static string ShortSum(string sum) => sum.Length > SumLetters ? sum[..SumLetters] : sum;

    /// <summary>Tabs separate the cells: a Windows file name cannot hold one.</summary>
    public string ToLine() => string.Join('\t',
        Path, SongsFolder, Song, ChangedUtc.ToString("o", CultureInfo.InvariantCulture), Size.ToString(CultureInfo.InvariantCulture), Sum, Bars, SongName);

    /// <summary>Null for a line that is not whole.</summary>
    public static WrittenFile? FromLine(string line)
    {
        string[] cells = line.TrimEnd('\r').Split('\t');
        if (cells.Length is not (CellCount or CellCount + 1)
            || !DateTime.TryParse(cells[3], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime changed)
            || !long.TryParse(cells[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out long size))
        {
            return null;
        }

        return new WrittenFile(cells[0], cells[1], cells[2], changed, size, cells[5], cells[6])
        {
            SongName = cells.Length > CellCount ? cells[CellCount] : "",
        };
    }
}

/// <summary>
/// The list written-files.tsv of one run. It grows file by file while the run goes on, so a run that is stopped or cut off
/// still has it. Several songs write at the same time, so each line is added under one lock.
/// </summary>
/// <param name="reportFolder">Makes the run's report folder at the first file, and gives the same one after that.</param>
public sealed class WrittenList(string outputFolder, string songsFolder, Func<string> reportFolder, Action<string, string>? noteLine = null)
{
    private readonly object gate = new();
    private readonly string fullSongsFolder = FullFolder(songsFolder);

    /// <summary>A folder written in one way, so two spellings of it compare as the same.</summary>
    public static string FullFolder(string folder) => System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(folder));

    public void Add(string path, byte[] bytes, string song, string bars, string songName)
    {
        // Worked out before the lock, so the songs of a parallel run do not wait for each other's sums.
        string sum = WrittenFile.ShortSum(FileSum.Of(bytes));
        try
        {
            var written = new FileInfo(path);
            var line = new WrittenFile(System.IO.Path.GetRelativePath(outputFolder, path), fullSongsFolder, song,
                written.LastWriteTimeUtc, written.Length, sum, bars)
            { SongName = songName };
            Append(line.ToLine() + "\n");
            noteLine?.Invoke(path, line.ToLine());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The file itself is saved. Without its line it counts as the user's own, which is the safe side.
        }
    }

    private void Append(string line)
    {
        lock (gate)
        {
            string folder = reportFolder();
            Directory.CreateDirectory(folder);
            File.AppendAllText(System.IO.Path.Combine(folder, ReportWriter.WrittenFilesName), line, new UTF8Encoding(false));
        }
    }
}
