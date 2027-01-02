using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Analyzer;

/// <summary>A song file as the store knows it. The checksum names the song: a copy or a moved file has the same one.</summary>
public readonly record struct SongStamp(string Path, long Size, DateTime ModifiedUtc, SongId Checksum);

/// <summary>What a stored block holds. The name also carries the version of the result, so a better method does not read old results.</summary>
public readonly record struct StoreKind(string Name)
{
    public static StoreKind Notes { get; } = new("notes/1");
}

/// <summary>
/// The results of the Analyzer on disk, so that a folder of many thousand songs is read only once. Data files of up to 256 MB are only added to, and an
/// index says what lies where; it is written after the data, and what it does not name does not exist. Anything damaged is thrown away and worked out again,
/// never reported as an error. One process writes; another one that opens the store reads it and keeps its own new results in memory.
/// </summary>
public sealed class AnalysisStore : IDisposable
{
    public const string RunsSentence = "The analysis is running. Stop it first, then empty the store.";
    public const string OtherWindowSentence = "Another ScoreShaper window uses the store. Close it first, then empty the store.";

    private const string LockFileName = "lock";
    private const string DataFilePattern = "data-*.bin";
    private const string NewIndexName = "index.new";
    private const long BytesPerMegabyte = 1024 * 1024;
    private const int LongestDataFile = 256 * 1024 * 1024;

    private readonly object gate = new();
    private readonly string folder;
    private readonly Action<string> log;
    private readonly int longestFile;
    private readonly FileStream? writeLock;
    private readonly Dictionary<BlockKey, byte[]> inMemory = [];
    private readonly Dictionary<int, FileStream> dataFiles = [];
    private StoreIndex index = new();
    private FileStream? indexFile;
    private int lastFile;
    private int runs;

    private AnalysisStore(string folder, Action<string> log, int longestFile)
    {
        this.folder = folder;
        this.log = log;
        this.longestFile = longestFile;
        writeLock = TakeLock();
        Load();
        TidyWhenHalfIsUnused();
    }

    public static string DefaultFolder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ProductInfo.Name, "analysis");

    /// <summary>False when another process writes to the store, or the folder cannot be written to.</summary>
    public bool CanWrite => writeLock is not null;

    /// <summary>How many song files had to be read to know their checksum.</summary>
    internal int FilesRead { get; private set; }

    internal StoreIndex Index => index;

    /// <param name="log">Gets one line when something had to be thrown away.</param>
    /// <param name="longestDataFile">For tests: a shorter data file.</param>
    public static AnalysisStore Open(string folder, Action<string>? log = null, int longestDataFile = LongestDataFile) => new(folder, log ?? (_ => { }), longestDataFile);

    private static bool IsFileProblem(Exception error) => error is IOException or UnauthorizedAccessException;

    private string PathOf(int file) => Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"data-{file:0000}.bin"));

    private string IndexPath => Path.Combine(folder, StoreIndex.FileName);

    private FileStream? TakeLock()
    {
        try
        {
            Directory.CreateDirectory(folder);
            return new FileStream(Path.Combine(folder, LockFileName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            return null;
        }
    }

    private void Load()
    {
        var ending = StoreIndex.Ending.Whole;
        long good = 0;
        try
        {
            if (File.Exists(IndexPath))
            {
                using var stream = new FileStream(IndexPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                (ending, good) = index.Read(stream);
                index.Trim();
            }

            if (ending == StoreIndex.Ending.Useless)
            {
                log("The stored analysis is of another version or damaged: it is built again.");
            }
            else if (ending == StoreIndex.Ending.Shortened && CanWrite)
            {
                log("The end of the stored analysis was damaged: that part is built again.");
            }

            if (CanWrite)
            {
                OpenForWriting(ending == StoreIndex.Ending.Useless ? 0 : good);
            }
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            log("The stored analysis could not be read: " + error.Message);
            index = new StoreIndex();
            indexFile = null;
        }
    }

    /// <summary>Cuts the index behind its last good row and removes the data files that no row names.</summary>
    private void OpenForWriting(long goodBytes)
    {
        indexFile = new FileStream(IndexPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
        indexFile.SetLength(goodBytes);
        indexFile.Position = goodBytes;
        if (goodBytes == 0)
        {
            indexFile.Write(StoreIndex.Header());
            indexFile.Flush();
        }

        var named = index.Blocks.Values.Select(block => block.File).ToHashSet();
        lastFile = named.DefaultIfEmpty(1).Max();
        foreach (string path in Directory.GetFiles(folder, DataFilePattern).Where(path => !named.Any(file => PathOf(file).Equals(path, StringComparison.OrdinalIgnoreCase))))
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// What the store knows of a song file. With the size and the date it had last time the file is not read; else its checksum is worked out, which finds
    /// a moved, renamed or copied song again.
    /// </summary>
    public SongStamp Stamp(string path)
    {
        var file = new FileInfo(path);
        var key = PathKey(file.FullName);
        long modified = file.LastWriteTimeUtc.Ticks;
        lock (gate)
        {
            if (index.Files.TryGetValue(key, out var known) && known.Size == file.Length && known.ModifiedTicks == modified)
            {
                return new SongStamp(file.FullName, file.Length, file.LastWriteTimeUtc, known.Song);
            }
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var song = SongId.Of(SHA256.HashData(stream));
        var now = new KnownFile(stream.Length, modified, song);
        lock (gate)
        {
            FilesRead++;
            index.Files[key] = now;
            AddToIndex(StoreIndex.RowOf(key, now));
        }

        return new SongStamp(file.FullName, now.Size, file.LastWriteTimeUtc, song);
    }

    private static SongId PathKey(string fullPath) => SongId.Of(SHA256.HashData(Encoding.UTF8.GetBytes(fullPath.ToUpperInvariant())));

    private static BlockKey KeyOf(SongStamp stamp, StoreKind kind) =>
        new(stamp.Checksum, BinaryPrimitives.ReadUInt64LittleEndian(SHA256.HashData(Encoding.UTF8.GetBytes(kind.Name))));

    public bool Has(SongStamp stamp, StoreKind kind)
    {
        var key = KeyOf(stamp, kind);
        lock (gate)
        {
            return inMemory.ContainsKey(key) || index.Blocks.ContainsKey(key);
        }
    }

    /// <summary>The stored bytes, or null when there are none or they were damaged.</summary>
    public byte[]? TryGet(SongStamp stamp, StoreKind kind)
    {
        var key = KeyOf(stamp, kind);
        lock (gate)
        {
            if (inMemory.TryGetValue(key, out byte[]? kept))
            {
                return kept;
            }

            if (!index.Blocks.TryGetValue(key, out var block))
            {
                return null;
            }

            if (ReadBlock(block) is { } bytes)
            {
                return bytes;
            }

            index.Blocks.Remove(key);
            log("A stored result was damaged: it is worked out again.");
            return null;
        }
    }

    private byte[]? ReadBlock(StoredBlock block)
    {
        try
        {
            var bytes = new byte[block.Length];
            var file = DataFile(block.File);
            file.Position = block.Offset;
            file.ReadExactly(bytes);
            return Crc32.Of(bytes) == block.Check ? bytes : null;
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            return null;
        }
    }

    public void Put(SongStamp stamp, StoreKind kind, byte[] bytes)
    {
        var key = KeyOf(stamp, kind);
        lock (gate)
        {
            if (indexFile is null)
            {
                inMemory[key] = bytes;
                return;
            }

            try
            {
                var block = Append(bytes);
                index.Blocks[key] = block;
                AddToIndex(StoreIndex.RowOf(key, block));
            }
            catch (Exception error) when (IsFileProblem(error))
            {
                // A full disk: the result still counts until the app closes.
                inMemory[key] = bytes;
            }
        }
    }

    private StoredBlock Append(byte[] bytes)
    {
        var file = DataFile(lastFile);
        if (file.Length > 0 && file.Length + bytes.Length > longestFile)
        {
            lastFile++;
            file = DataFile(lastFile);
        }

        int offset = (int)file.Length;
        file.Position = offset;
        file.Write(bytes);
        file.Flush();
        return new StoredBlock(lastFile, offset, bytes.Length, Crc32.Of(bytes));
    }

    private FileStream DataFile(int number)
    {
        if (!dataFiles.TryGetValue(number, out var file))
        {
            file = CanWrite
                ? new FileStream(PathOf(number), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete)
                : new FileStream(PathOf(number), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            dataFiles[number] = file;
        }

        return file;
    }

    private void AddToIndex(byte[] row)
    {
        if (indexFile is null)
        {
            return;
        }

        try
        {
            indexFile.Write(row);
            indexFile.Flush();
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            // The entry is known until the app closes, and is found again by reading the song.
        }
    }

    /// <summary>The bytes the store takes on the disk.</summary>
    public long Size => SizeOf(folder);

    /// <summary>The bytes a store takes on the disk, without opening it.</summary>
    public static long SizeOf(string folder)
    {
        try
        {
            var directory = new DirectoryInfo(folder);
            return directory.Exists ? directory.EnumerateFiles().Sum(file => file.Length) : 0;
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            return 0;
        }
    }

    /// <summary>The line of the Settings page.</summary>
    public static string SizeText(long bytes) => bytes < BytesPerMegabyte
        ? "Less than 1 MB is stored."
        : string.Create(CultureInfo.InvariantCulture, $"{bytes / BytesPerMegabyte} MB are stored.");

    /// <summary>Marks an analysis as running until the result is disposed: the store is not emptied or tidied under it.</summary>
    public IDisposable BeginRun()
    {
        lock (gate)
        {
            runs++;
        }

        return new RunMark(this);
    }

    private void EndRun()
    {
        lock (gate)
        {
            runs--;
            TidyWhenHalfIsUnused();
        }
    }

    /// <summary>Throws everything away. Gives back "" or the sentence that says why not.</summary>
    public string Empty()
    {
        lock (gate)
        {
            if (runs > 0)
            {
                return RunsSentence;
            }

            if (!CanWrite)
            {
                return OtherWindowSentence;
            }

            try
            {
                Close();
                inMemory.Clear();
                index = new StoreIndex();
                OpenForWriting(0);
                return "";
            }
            catch (Exception error) when (IsFileProblem(error))
            {
                return "The store could not be emptied: " + error.Message;
            }
        }
    }

    /// <summary>
    /// Writes the store anew when more than half of its data is not needed any more: results that were replaced, and results of songs that no known path
    /// holds now.
    /// </summary>
    private void TidyWhenHalfIsUnused()
    {
        if (!CanWrite || indexFile is null || runs > 0)
        {
            return;
        }

        var songs = index.Files.Values.Select(file => file.Song).ToHashSet();
        var needed = index.Blocks.Where(pair => songs.Contains(pair.Key.Song)).ToList();
        try
        {
            long all = Directory.GetFiles(folder, DataFilePattern).Sum(path => new FileInfo(path).Length);
            if (needed.Sum(pair => (long)pair.Value.Length) * 2 < all)
            {
                Tidy(needed);
            }
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            log("The stored analysis could not be tidied: " + error.Message);
        }
    }

    /// <summary>The blocks go into new data files and a new index takes the place of the old one in one step, so a stop at any moment leaves one whole store.</summary>
    private void Tidy(List<KeyValuePair<BlockKey, StoredBlock>> needed)
    {
        var kept = new StoreIndex();
        lastFile++;
        string newIndex = Path.Combine(folder, NewIndexName);
        using (var file = new BufferedStream(new FileStream(newIndex, FileMode.Create, FileAccess.Write)))
        {
            file.Write(StoreIndex.Header());
            foreach (var (path, known) in index.Files)
            {
                kept.Files[path] = known;
                file.Write(StoreIndex.RowOf(path, known));
            }

            foreach (var (key, block) in needed.OrderBy(pair => (pair.Value.File, pair.Value.Offset)))
            {
                if (ReadBlock(block) is not { } bytes)
                {
                    continue;
                }

                kept.Blocks[key] = Append(bytes);
                file.Write(StoreIndex.RowOf(key, kept.Blocks[key]));
            }
        }

        Close();
        File.Move(newIndex, IndexPath, overwrite: true);
        index = kept;
        OpenForWriting(new FileInfo(IndexPath).Length);
    }

    private void Close()
    {
        indexFile?.Dispose();
        indexFile = null;
        foreach (var file in dataFiles.Values)
        {
            file.Dispose();
        }

        dataFiles.Clear();
    }

    public void Dispose()
    {
        lock (gate)
        {
            Close();
            writeLock?.Dispose();
        }
    }

    private sealed class RunMark(AnalysisStore store) : IDisposable
    {
        private bool isOver;

        public void Dispose()
        {
            if (!isOver)
            {
                isOver = true;
                store.EndRun();
            }
        }
    }
}
