using System.Buffers.Binary;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Analyzer;

/// <summary>The first 128 bits of a SHA-256 checksum. Two halves, because .NET's own 128-bit number takes more room in a list.</summary>
public readonly record struct SongId(ulong First, ulong Second)
{
    public static SongId Of(ReadOnlySpan<byte> sha256) => Read(sha256);

    internal static SongId Read(ReadOnlySpan<byte> bytes) => new(BinaryPrimitives.ReadUInt64LittleEndian(bytes), BinaryPrimitives.ReadUInt64LittleEndian(bytes[sizeof(ulong)..]));

    internal void Write(Span<byte> bytes)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(bytes, First);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes[sizeof(ulong)..], Second);
    }
}

/// <summary>Where a stored block lies: the number of the data file, its place in it, its length and its check number.</summary>
internal readonly record struct StoredBlock(int File, int Offset, int Length, uint Check);

/// <summary>What is known of a song file at a path: as long as size and date are the same, the song is the one with this checksum.</summary>
internal readonly record struct KnownFile(long Size, long ModifiedTicks, SongId Song);

/// <summary>One result of one song. The kind is a number made of its name.</summary>
internal readonly record struct BlockKey(SongId Song, ulong Kind);

/// <summary>
/// The list of everything in the store, in memory and as a file of rows of one length that is only added to. A later row about the same thing counts. A row
/// that was cut off or damaged ends the list: what comes after it is not read.
/// </summary>
internal sealed class StoreIndex
{
    public const string FileName = "index.bin";

    /// <summary>Raised when the rows change; a store with another number is emptied.</summary>
    internal const int Version = 1;

    private const uint Mark = 0x49415353; // "SSAI": ScoreShaper analysis index
    private const int RowBytes = 64;
    private const int CheckAt = RowBytes - sizeof(uint);
    private const byte BlockRow = 1;
    private const byte FileRow = 2;

    public Dictionary<BlockKey, StoredBlock> Blocks { get; } = [];

    /// <summary>By a number made of the path.</summary>
    public Dictionary<SongId, KnownFile> Files { get; } = [];

    /// <summary>How the file ended that <see cref="Read"/> read.</summary>
    public enum Ending
    {
        Whole,

        /// <summary>The file was cut off or damaged: the rows before that place count.</summary>
        Shortened,

        /// <summary>No index of this version: nothing of it counts.</summary>
        Useless,
    }

    /// <summary>Reads the rows and gives back how many bytes of the file count.</summary>
    public (Ending Ending, long GoodBytes) Read(Stream stream)
    {
        var header = new byte[RowBytes];
        bool isOurs = stream.ReadAtLeast(header, RowBytes, throwOnEndOfStream: false) == RowBytes && IsWhole(header)
            && BinaryPrimitives.ReadUInt32LittleEndian(header) == Mark && BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4)) == Version;
        if (!isOurs)
        {
            return (Ending.Useless, 0);
        }

        long good = RowBytes;
        var row = new byte[RowBytes];
        while (true)
        {
            int read = stream.ReadAtLeast(row, RowBytes, throwOnEndOfStream: false);
            if (read == 0)
            {
                return (Ending.Whole, good);
            }

            if (read < RowBytes || !IsWhole(row) || !Take(row))
            {
                return (Ending.Shortened, good);
            }

            good += RowBytes;
        }
    }

    /// <summary>Gives back the room the lists kept for growing: of a large folder nearly everything is known already.</summary>
    public void Trim()
    {
        Blocks.TrimExcess();
        Files.TrimExcess();
    }

    private bool Take(ReadOnlySpan<byte> row)
    {
        var first = SongId.Read(row[4..]);
        switch (row[0])
        {
            case BlockRow:
                Blocks[new BlockKey(first, BinaryPrimitives.ReadUInt64LittleEndian(row[20..]))] = new StoredBlock(
                    BinaryPrimitives.ReadInt32LittleEndian(row[28..]), BinaryPrimitives.ReadInt32LittleEndian(row[32..]),
                    BinaryPrimitives.ReadInt32LittleEndian(row[36..]), BinaryPrimitives.ReadUInt32LittleEndian(row[40..]));
                return true;
            case FileRow:
                Files[first] = new KnownFile(
                    BinaryPrimitives.ReadInt64LittleEndian(row[20..]), BinaryPrimitives.ReadInt64LittleEndian(row[28..]), SongId.Read(row[36..]));
                return true;
            default:
                return false;
        }
    }

    public static byte[] Header()
    {
        var row = new byte[RowBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(row, Mark);
        BinaryPrimitives.WriteInt32LittleEndian(row.AsSpan(4), Version);
        return Checked(row);
    }

    public static byte[] RowOf(BlockKey key, StoredBlock block)
    {
        var row = new byte[RowBytes];
        row[0] = BlockRow;
        key.Song.Write(row.AsSpan(4));
        BinaryPrimitives.WriteUInt64LittleEndian(row.AsSpan(20), key.Kind);
        BinaryPrimitives.WriteInt32LittleEndian(row.AsSpan(28), block.File);
        BinaryPrimitives.WriteInt32LittleEndian(row.AsSpan(32), block.Offset);
        BinaryPrimitives.WriteInt32LittleEndian(row.AsSpan(36), block.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(row.AsSpan(40), block.Check);
        return Checked(row);
    }

    public static byte[] RowOf(SongId path, KnownFile file)
    {
        var row = new byte[RowBytes];
        row[0] = FileRow;
        path.Write(row.AsSpan(4));
        BinaryPrimitives.WriteInt64LittleEndian(row.AsSpan(20), file.Size);
        BinaryPrimitives.WriteInt64LittleEndian(row.AsSpan(28), file.ModifiedTicks);
        file.Song.Write(row.AsSpan(36));
        return Checked(row);
    }

    private static byte[] Checked(byte[] row)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(row.AsSpan(CheckAt), Crc32.Of(row.AsSpan(..CheckAt)));
        return row;
    }

    private static bool IsWhole(ReadOnlySpan<byte> row) => BinaryPrimitives.ReadUInt32LittleEndian(row[CheckAt..]) == Crc32.Of(row[..CheckAt]);
}
