using System.Collections.Concurrent;
using System.Text;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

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
/// once is never saved again by a later run or by the watch folder. A line of earlier runs holds a part back only when
/// all of this is true: it was written with this version of the music keys and with the compare settings of this run, its riff file is there and was not written
/// over with other music, and it does not belong to the song of the part (see <see cref="EarlierRunOwner"/>).
/// </summary>
public sealed class PartRegister
{
    public const string IndexFileName = "part-index.tsv";
    private const char Separator = '\t';
    private const int ColumnsPerLine = 4;
    private const char VersionSeparator = '|';

    /// <summary>Goes up when the same music gets another key; lines of another version never count, but stay in the list.</summary>
    private const string KeyVersion = "2";

    /// <summary>Lines from before the key version was written.</summary>
    private const string FirstKeyVersion = "1";

    /// <summary>The notice when the list has riffs that were compared with other settings than this run's.</summary>
    public const string OtherSettingsNotice =
        "The riffs saved before were compared with other settings (Match by, Match transposed, Match octaves), so they can be saved again.";

    private const string SongEnd = " · ";
    private const string PartStart = " Part ";

    // Another PC can share the save folder: its run holds the lock for a moment, so this one waits a few seconds.
    private const string LockEnding = ".lock";
    private const int TriesWhileTheListIsInUse = 50;
    private static readonly TimeSpan PauseBetweenTries = TimeSpan.FromMilliseconds(100);

    private readonly ConcurrentDictionary<(string Instrument, string Music), (PartOrder Order, string Description)> claims = new();
    private readonly Dictionary<(string Instrument, string Music), IndexEntry> earlierRuns;
    private readonly ILookup<string, IndexEntry> earlierRunsByFile;
    private readonly ConcurrentDictionary<(string Instrument, string Music), bool> outOfDate = new();
    private readonly string outputFolder;
    private readonly string inputFolder;
    private readonly string compareMark;
    private readonly List<string[]> otherVersionLines;
    private readonly Func<string, bool> fileExists;
    private readonly Func<string, bool> folderExists;
    private readonly object addLock = new();

    private PartRegister(
        string outputFolder, string inputFolder, string compareMark, ListContents list, Func<string, bool> fileExists, Func<string, bool> folderExists)
    {
        this.outputFolder = outputFolder;
        this.inputFolder = inputFolder;
        this.compareMark = compareMark;
        this.fileExists = fileExists;
        this.folderExists = folderExists;
        otherVersionLines = list.OtherVersionLines;
        earlierRuns = list.Entries;
        earlierRunsByFile = earlierRuns.Values.ToLookup(entry => FullPath(entry.RelativeFile), StringComparer.OrdinalIgnoreCase);
    }

    private string FullPath(string file) => Path.GetFullPath(Path.Combine(outputFolder, file));

    /// <summary>One line of the part index: a kept part, how to name it, and its first file (relative to the save folder).</summary>
    private sealed record IndexEntry(string Instrument, string Music, string Description, string RelativeFile);

    /// <summary>The list of another PC that OneDrive kept beside the list, for example part-index-LAPTOP.tsv.</summary>
    private const string ExtraListPattern = "part-index-*.tsv";

    /// <summary>
    /// What the list files hold. Entries count; missing lines name a file that is not in the save folder: they do not count, but stay in the list,
    /// because the folder may only be missing on this PC.
    /// </summary>
    private sealed record ListContents(
        Dictionary<(string Instrument, string Music), IndexEntry> Entries, List<string[]> OtherVersionLines, List<string[]> MissingLines, string[] ExtraFiles);

    public static string IndexPath(string outputFolder) => Path.Combine(outputFolder, ReportWriter.ReportsFolderName, IndexFileName);

    /// <summary>How reports and messages name a part, for example "Song.gp · Guitar 1 Part 12".</summary>
    public static string Describe(string relativePath, string group, int partNumber)
    {
        string groupText = group.Length > 0 ? $"{group} " : "";
        return $"{relativePath}{SongEnd}{groupText}Part {partNumber}";
    }

    /// <summary>The song's path in a part's name ("Song.gp · Guitar 1 Part 12"), or "" for a part of the same song ("Part 3").</summary>
    public static string SongPathOf(string description)
    {
        int end = description.IndexOf(SongEnd, StringComparison.Ordinal);
        return end < 0 ? "" : description[..end];
    }

    /// <summary>Remove = Off: a part that comes back in its own song and track is written again.</summary>
    public bool KeepsRepeatsInSongs { get; set; }

    /// <summary>
    /// The one rule for "that part has the music already, but it is no reason to leave this one out": repeats stay in and both
    /// are parts of the same song and track. Another track of the song stays a reason.
    /// </summary>
    public bool IsRepeatThatStays(string owner, string description) =>
        KeepsRepeatsInSongs && SongAndTrackOf(owner).Equals(SongAndTrackOf(description), StringComparison.OrdinalIgnoreCase);

    /// <summary>"Song.gp · Guitar Part 12" without the part number.</summary>
    private static string SongAndTrackOf(string description)
    {
        int number = description.LastIndexOf(PartStart, StringComparison.Ordinal);
        return number < 0 ? description : description[..number];
    }

    /// <summary>True when the list has lines of another version only: a new list is started and riffs can be saved once more.</summary>
    public bool StartsNewList => earlierRuns.Count == 0 && otherVersionLines.Any(columns => !IsOfOtherSettings(columns) && File.Exists(FullPath(columns[3])));

    /// <summary>True when the list has lines of this version that were compared with other settings.</summary>
    public bool HasLinesOfOtherSettings => otherVersionLines.Any(columns => IsOfOtherSettings(columns) && fileExists(FullPath(columns[3])));

    private static bool IsOfOtherSettings(string[] columns)
    {
        var (version, mark, _) = ReadFirstColumn(columns[0]);
        return version == KeyVersion && mark.Length > 0;
    }

    /// <summary>What the signs of the riffs depend on: how notes are compared, and the pitch rule that really applies.</summary>
    private static string CompareMarkOf(MatchSettings match)
    {
        string notes = match.Compare == CompareMode.Exact ? "exact" : "notes and rhythm";
        string octaveRule = match.OctaveCopiesMatch ? "any octave" : "same pitch";
        string pitch = match.TransposedCopiesMatch ? "any key" : octaveRule;
        return $"{notes},{pitch}";
    }

    /// <summary>A list with no lines, for a run that could not read the real one.</summary>
    public static PartRegister Empty(string outputFolder, string inputFolder, MatchSettings? match = null) =>
        new(outputFolder, inputFolder, CompareMarkOf(match ?? new MatchSettings()), new ListContents([], [], [], []), File.Exists, Directory.Exists);

    /// <summary>Reads the parts kept by earlier runs; entries whose file was deleted since do not count.</summary>
    /// <param name="inputFolder">The songs folder, to see which songs are gone ("" when only the list is rewritten).</param>
    /// <param name="fileExists">Asks for a riff file; tests hand in their own answer.</param>
    /// <param name="folderExists">Asks for the save folder, only for a file that was not found.</param>
    /// <param name="match">The compare settings of the run: only lines made with them count. Null = the settings of a new install.</param>
    public static PartRegister Load(
        string outputFolder, string inputFolder = "", Func<string, bool>? fileExists = null, Func<string, bool>? folderExists = null, MatchSettings? match = null)
    {
        var askFile = fileExists ?? File.Exists;
        var askFolder = folderExists ?? Directory.Exists;
        string mark = CompareMarkOf(match ?? new MatchSettings());
        return new PartRegister(outputFolder, inputFolder, mark, ReadList(outputFolder, mark, askFile, askFolder), askFile, askFolder);
    }

    /// <summary>A file that is not found still counts while the save folder cannot be reached: nobody knows then that it was deleted.</summary>
    private static bool StillCounts(string outputFolder, string file, Func<string, bool> fileExists, Func<string, bool> folderExists) =>
        fileExists(Path.Combine(outputFolder, file)) || !folderExists(outputFolder);

    private static string[] ExtraListFiles(string outputFolder)
    {
        string reports = Path.GetDirectoryName(IndexPath(outputFolder))!;
        return Directory.Exists(reports) ? Directory.GetFiles(reports, ExtraListPattern) : [];
    }

    private static ListContents ReadList(string outputFolder, string compareMark, Func<string, bool> fileExists, Func<string, bool> folderExists)
    {
        var entries = new Dictionary<(string Instrument, string Music), IndexEntry>();
        var otherVersionLines = new List<string[]>();
        var missingLines = new List<string[]>();
        string path = IndexPath(outputFolder);
        string[] extraFiles = ExtraListFiles(outputFolder);
        // The list itself comes last, so its line wins over one of another PC with the same music.
        string[] listFiles = File.Exists(path) ? [.. extraFiles, path] : extraFiles;
        var lines = listFiles.SelectMany(file => WhenFree(() => File.ReadAllLines(file)));
        var listed = lines.Select(line => line.Split(Separator))
            .Where(columns => columns.Length == ColumnsPerLine && IsInside(outputFolder, columns[3]));
        foreach (string[] columns in listed)
        {
            var (version, mark, instrument) = ReadFirstColumn(columns[0]);
            if (version != KeyVersion || mark != compareMark)
            {
                otherVersionLines.Add(columns);
            }
            else if (StillCounts(outputFolder, columns[3], fileExists, folderExists))
            {
                entries[(instrument, columns[1])] = new IndexEntry(instrument, columns[1], columns[2], columns[3]);
            }
            else
            {
                missingLines.Add(columns);
            }
        }

        return new ListContents(entries, otherVersionLines, missingLines, extraFiles);
    }

    /// <summary>
    /// The list can come with a save folder from somebody else: a full path or one that leads out of the folder is never looked up, which could
    /// make Windows contact a foreign computer.
    /// </summary>
    private static bool IsInside(string outputFolder, string file) =>
        !Path.IsPathRooted(file) && SourceScanner.IsSameOrInside(Path.GetFullPath(Path.Combine(outputFolder, file)), outputFolder);

    /// <summary>Holds the list for this run alone until it is disposed; the lock file goes away with it.</summary>
    private static FileStream LockList(string outputFolder)
    {
        string path = IndexPath(outputFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return WhenFree(() => new FileStream(path + LockEnding, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose));
    }

    /// <summary>Tries again for a few seconds while another run has the file; the last problem goes to the caller.</summary>
    private static T WhenFree<T>(Func<T> open)
    {
        for (int attempt = 1; attempt < TriesWhileTheListIsInUse; attempt++)
        {
            try
            {
                return open();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(PauseBetweenTries);
            }
        }

        return open();
    }

    // Version 2.10.0 takes the first and the last piece, so it reads past the mark.
    private string FirstColumn(string instrument) => $"{KeyVersion}{VersionSeparator}{compareMark}{VersionSeparator}{instrument}";

    /// <summary>The mark is "" for a line without one, which counts as a line of an older version.</summary>
    private static (string Version, string Mark, string Instrument) ReadFirstColumn(string column)
    {
        string[] pieces = column.Split(VersionSeparator);
        if (pieces.Length == 1)
        {
            return (FirstKeyVersion, "", column);
        }

        return (pieces[0], pieces.Length > 2 ? pieces[1] : "", pieces[^1]);
    }

    /// <summary>
    /// The part an earlier run kept with this music, or null when this part may be written: there is none, or the line
    /// belongs to the part's own song. That is the same part of the same song, a track name the song no longer has, or a
    /// song file that is gone and was saved under another ending (Song.gp5, now Song.gp).
    /// </summary>
    public string? EarlierRunOwner(string instrument, string music, FileReport song, string description)
    {
        if (outOfDate.ContainsKey((instrument, music)) || !earlierRuns.TryGetValue((instrument, music), out var entry))
        {
            return null;
        }

        // Capital letters do not make another song: Windows takes "riff.gp" and "Riff.gp" for one file.
        bool isOwnLine = entry.Description.Equals(description, StringComparison.OrdinalIgnoreCase)
            || IsRepeatThatStays(entry.Description, description)
            || NamesGoneTrack(entry.Description, song)
            || NamesReplacedFile(entry.Description, song.RelativePath);
        return isOwnLine ? null : entry.Description;
    }

    /// <summary>True when the line is this song's and names a track the song has not (only known with one file set per track).</summary>
    private static bool NamesGoneTrack(string line, FileReport song)
    {
        string songStart = song.RelativePath + SongEnd;
        if (song.TrackNames.Count == 0 || !line.StartsWith(songStart, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string rest = line[songStart.Length..];
        int nameLength = rest.LastIndexOf(PartStart, StringComparison.Ordinal);
        return nameLength > 0 && !song.TrackNames.Contains(rest[..nameLength], StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>True when the line's song is this path with another song ending and that file is not in the songs folder.</summary>
    private bool NamesReplacedFile(string line, string relativePath) => inputFolder.Length > 0 && InputFileTypes.All
        .Select(ending => Path.ChangeExtension(relativePath, ending))
        .Where(other => line.StartsWith(other + SongEnd, StringComparison.OrdinalIgnoreCase))
        .Any(other => !File.Exists(Path.Combine(inputFolder, other)));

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
    public string EarlierRunFileName(string instrument, string music) => Path.GetFileName(EarlierRunFile(instrument, music));

    /// <summary>The full path of the file an earlier run kept for this music, or "" when there is none.</summary>
    public string EarlierRunFile(string instrument, string music) =>
        earlierRuns.TryGetValue((instrument, music), out var entry) ? FullPath(entry.RelativeFile) : "";

    /// <summary>
    /// Claims the music for this part. Returns the part that claimed it earlier in run order (this part is then not
    /// written), or null when this part is the earliest so far and should be written.
    /// </summary>
    public string? Claim(string instrument, string music, PartOrder order, string description)
    {
        var mine = (order, description);
        var owner = claims.AddOrUpdate((instrument, music), mine, (_, earlier) => order.IsBefore(earlier.Order) ? mine : earlier);
        return owner.Order.IsBefore(order) && !IsRepeatThatStays(owner.Description, description) ? owner.Description : null;
    }

    /// <summary>
    /// Adds one line for a part that was just written with a music key. The whole list is written again when the run ends; this
    /// line only counts when it never gets there. A list that cannot be written never fails the part.
    /// </summary>
    public void AddNow(string relativePath, PartReport part)
    {
        string? file = LibraryChecks.FirstSavedFile(part);
        if (part.Status != FileStatus.Success || part.MusicKey.Length == 0 || file == null)
        {
            return;
        }

        string description = Describe(relativePath, part.Group, part.PartNumber);
        string line = string.Join(Separator, FirstColumn(part.InstrumentKey), part.MusicKey, description, Path.GetRelativePath(outputFolder, file));
        lock (addLock)
        {
            try
            {
                using var listLock = LockList(outputFolder);
                string path = IndexPath(outputFolder);
                // A line break first: the last line of a run that was cut off can lack its own.
                File.AppendAllText(path, Environment.NewLine + line, new UTF8Encoding(false));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The run writes the whole list at its end and says then when it cannot.
            }
        }
    }

    /// <summary>
    /// Writes the index again: the lines of earlier runs, without those whose file this run really wrote with other (or,
    /// with "Also across songs" off, unknown) music, plus every part this run kept, which takes the place of an old line
    /// with its music. Lines of another version stay as they are unless this run wrote their file.
    /// </summary>
    public void Save(string outputFolder, IReadOnlyList<FileReport> reports)
    {
        var written = reports.SelectMany(report => report.Parts.Select(part => (Report: report, Part: part)))
            .Where(entry => entry.Part.Status == FileStatus.Success).ToList();
        var musicByFile = written
            .SelectMany(entry => entry.Part.Outputs.Where(output => !PartWriter.IsSkippedOutputText(output))
                .Select(output => (File: Path.GetFullPath(output), Music: (entry.Part.InstrumentKey, entry.Part.MusicKey))))
            .ToLookup(file => file.File, file => file.Music, StringComparer.OrdinalIgnoreCase);
        // Read again while no other run can write: a run on another PC may have added lines since this one started.
        using var listLock = LockList(outputFolder);
        string path = IndexPath(outputFolder);
        bool isListThere = File.Exists(path) || ExtraListFiles(outputFolder).Length > 0;
        // A list that was cleared meanwhile does not get its missing lines back.
        var list = isListThere ? ReadList(outputFolder, compareMark, fileExists, folderExists) : new ListContents(earlierRuns, otherVersionLines, [], []);
        var entries = list.Entries.Values
            .Where(entry => musicByFile[FullPath(entry.RelativeFile)].All(music => music == (entry.Instrument, entry.Music)))
            .Where(entry => StillCounts(outputFolder, entry.RelativeFile, fileExists, folderExists))
            .ToDictionary(entry => (entry.Instrument, entry.Music));
        var keptNow = new Dictionary<(string Instrument, string Music), IndexEntry>();
        foreach (var (report, part) in written.Where(entry => entry.Part.MusicKey.Length > 0))
        {
            string? file = LibraryChecks.FirstSavedFile(part);
            if (file == null)
            {
                continue;
            }

            string relativeFile = Path.GetRelativePath(outputFolder, file);
            string description = Describe(report.RelativePath, part.Group, part.PartNumber);
            keptNow.TryAdd((part.InstrumentKey, part.MusicKey), new IndexEntry(part.InstrumentKey, part.MusicKey, description, relativeFile));
        }

        foreach (var (key, entry) in keptNow)
        {
            entries[key] = entry;
        }

        var lines = entries.Values.OrderBy(entry => entry.RelativeFile, StringComparer.OrdinalIgnoreCase)
            .Select(entry => string.Join(Separator, FirstColumn(entry.Instrument), entry.Music, entry.Description, entry.RelativeFile));
        // A missing riff that this run saved again, or whose file name it used, has no use any more.
        var stillMissing = list.MissingLines.Where(columns => !entries.ContainsKey((ReadFirstColumn(columns[0]).Instrument, columns[1])));
        var untouchedLines = list.OtherVersionLines.Concat(stillMissing).Where(columns => !musicByFile.Contains(FullPath(columns[3])))
            .Select(columns => string.Join(Separator, columns));
        // Swapped in whole, so a full disk never leaves half a list. A name with half an emoji is written too.
        string text = string.Concat(lines.Concat(untouchedLines).Distinct().Select(line => line + Environment.NewLine));
        SafeFile.WriteAllText(path, text, new UTF8Encoding(false));
        // Only now: their lines are in the one list, and lines taken out on purpose must not come back from them.
        DeleteExtraLists(list.ExtraFiles);
    }

    private static void DeleteExtraLists(string[] files)
    {
        foreach (string file in files)
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The file is read again by the next run, which tries once more.
            }
        }
    }
}
