using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The score text (score.gpif) of a Guitar Pro 6 to 8 file: the zip entry of a .gp file, or the file of that name in the container of a .gpx file, which is a
/// list of files in blocks of 4,096 bytes (read as alphaTab's GpxFileSystem reads it).
/// </summary>
internal static class ScoreText
{
    private const string ZipEntryName = "Content/score.gpif";
    private const string ContainerFileName = "score.gpif";
    internal const int MarkLength = 4; // "BCFS" or "BCFZ"
    internal const int BlockLength = 4096;
    internal const int FileEntry = 2;
    private const int NameOffset = 4;
    private const int NameLength = 127;
    internal const int SizeOffset = 0x8C;
    internal const int BlockListOffset = 0x94;

    /// <summary>The text, or null for any other kind of file and for one that cannot be read this way.</summary>
    public static string? Of(byte[] fileBytes)
    {
        try
        {
            if (FileSignatures.IsZip(fileBytes))
            {
                return TextOfZip(fileBytes);
            }

            if (FileSignatures.IsPackedGpx(fileBytes))
            {
                return TextOfContainer(NestingGuard.UnpackGpx(fileBytes));
            }

            return FileSignatures.StartsWith(fileBytes, "BCFS") ? TextOfContainer(fileBytes) : null;
        }
        catch (InvalidDataException)
        {
            // alphaTab read the file, so it is a song; only the repairs that need its text are skipped.
            return null;
        }
    }

    private static string? TextOfZip(byte[] fileBytes)
    {
        using var zip = new ZipArchive(new MemoryStream(fileBytes), ZipArchiveMode.Read);
        var entry = zip.GetEntry(ZipEntryName);
        if (entry is null)
        {
            return null;
        }

        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }

    /// <summary><paramref name="container"/> starts with its mark; the blocks are counted from the byte after it.</summary>
    internal static string? TextOfContainer(byte[] container)
    {
        var data = container.AsSpan(Math.Min(MarkLength, container.Length));
        for (int at = BlockLength; at + BlockListOffset <= data.Length; at += BlockLength)
        {
            if (NumberAt(data, at) != FileEntry || NameAt(data, at) != ContainerFileName)
            {
                continue;
            }

            return TextOfBlocks(data, at);
        }

        return null;
    }

    private static string? TextOfBlocks(ReadOnlySpan<byte> data, int entry)
    {
        int size = NumberAt(data, entry + SizeOffset);
        var content = new MemoryStream();
        for (int listed = entry + BlockListOffset; listed + sizeof(int) <= data.Length; listed += sizeof(int))
        {
            int block = NumberAt(data, listed);
            long start = (long)block * BlockLength;
            if (block <= 0 || start >= data.Length || content.Length >= size)
            {
                break;
            }

            content.Write(data.Slice((int)start, Math.Min(BlockLength, data.Length - (int)start)));
        }

        content.SetLength(Math.Clamp(size, 0, content.Length));
        content.Position = 0;
        using var reader = new StreamReader(content, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static int NumberAt(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadInt32LittleEndian(data[at..]);

    private static string NameAt(ReadOnlySpan<byte> data, int entry)
    {
        var name = data.Slice(entry + NameOffset, NameLength);
        int end = name.IndexOf((byte)0);
        return Encoding.ASCII.GetString(end < 0 ? name : name[..end]);
    }
}
