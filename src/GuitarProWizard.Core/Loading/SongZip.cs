using System.Buffers.Binary;
using System.IO.Compression;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Opens the zip of a song for reading. alphaTab, and some other programs, store a wrong CRC-32 for the entries. .NET 10 does not compare it, .NET 11 does and
/// refuses the entry, so the right numbers are put in first. The content of the entries is not changed.
/// </summary>
internal static class SongZip
{
    // The places of the values in the records of a zip: the end record, a line of the file list, and the header in front of an entry.
    private const int EndRecordLength = 22;
    private const int EndRecordCount = 10;
    private const int EndRecordListPlace = 16;
    private const int ListLineLength = 46;
    private const int ListMethod = 10;
    private const int ListChecksum = 16;
    private const int ListPackedSize = 20;
    private const int ListUnpackedSize = 24;
    private const int ListNameLength = 28;
    private const int ListExtraLength = 30;
    private const int ListCommentLength = 32;
    private const int ListHeaderPlace = 42;
    private const int HeaderLength = 30;
    private const int HeaderFlags = 6;
    private const int HeaderChecksum = 14;
    private const int HeaderNameLength = 26;
    private const int HeaderExtraLength = 28;
    private const int ChecksumFollowsData = 8;
    private const int MarkLength = 4;
    private const int Stored = 0;
    private const int Deflated = 8;
    private const int ReadBlock = 64 * 1024;

    public static ZipArchive OpenRead(byte[] bytes) => new(new MemoryStream(WithRightChecksums(bytes)), ZipArchiveMode.Read);

    /// <summary>The same bytes when every number is right (or the zip cannot be followed: opening it says what is wrong), else a copy with the right ones.</summary>
    internal static byte[] WithRightChecksums(byte[] bytes)
    {
        byte[]? repaired = null;
        long unpacked = 0;
        foreach (int line in ListLines(bytes))
        {
            unpacked += ReadSize(bytes, line + ListUnpackedSize);
            if (unpacked > NestingGuard.LargestUnpackedZip)
            {
                break;
            }

            if (ChecksumOf(bytes, line) is not { } right || right == ReadSize(bytes, line + ListChecksum))
            {
                continue;
            }

            repaired ??= (byte[])bytes.Clone();
            Write(repaired, line, right);
        }

        return repaired ?? bytes;
    }

    /// <summary>Where each line of the file list starts; fewer when the list is damaged.</summary>
    private static IEnumerable<int> ListLines(byte[] bytes)
    {
        int end = bytes.AsSpan().LastIndexOf("PK\u0005\u0006"u8);
        if (end < 0 || end + EndRecordLength > bytes.Length)
        {
            yield break;
        }

        int count = ReadLength(bytes, end + EndRecordCount);
        long place = ReadSize(bytes, end + EndRecordListPlace);
        for (int index = 0; index < count; index++)
        {
            if (place + ListLineLength > bytes.Length || !bytes.AsSpan((int)place, MarkLength).SequenceEqual("PK\u0001\u0002"u8))
            {
                yield break;
            }

            int line = (int)place;
            yield return line;
            place = line + ListLineLength + ReadLength(bytes, line + ListNameLength) + ReadLength(bytes, line + ListExtraLength) + ReadLength(bytes, line + ListCommentLength);
        }
    }

    /// <summary>The right number of the entry; null when its data cannot be read.</summary>
    private static uint? ChecksumOf(byte[] bytes, int line)
    {
        int method = ReadLength(bytes, line + ListMethod);
        long packedSize = ReadSize(bytes, line + ListPackedSize);
        if (method is not (Stored or Deflated) || DataPlace(bytes, line) is not { } data || data + packedSize > bytes.Length)
        {
            return null;
        }

        var packed = new MemoryStream(bytes, data, (int)packedSize);
        try
        {
            using Stream content = method == Deflated ? new DeflateStream(packed, CompressionMode.Decompress) : packed;
            return ChecksumOf(content, ReadSize(bytes, line + ListUnpackedSize));
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    private static uint? ChecksumOf(Stream content, long size)
    {
        byte[] block = new byte[ReadBlock];
        uint checksum = 0;
        while (size > 0)
        {
            int read = content.Read(block, 0, (int)Math.Min(size, block.Length));
            if (read == 0)
            {
                return null;
            }

            checksum = Crc32.Of(checksum, block.AsSpan(0, read));
            size -= read;
        }

        return checksum;
    }

    /// <summary>Where the data of the entry starts, behind the header that the line of the list names.</summary>
    private static int? DataPlace(byte[] bytes, int line)
    {
        long header = ReadSize(bytes, line + ListHeaderPlace);
        if (header + HeaderLength > bytes.Length || !bytes.AsSpan((int)header, MarkLength).SequenceEqual("PK\u0003\u0004"u8))
        {
            return null;
        }

        int data = (int)header + HeaderLength + ReadLength(bytes, (int)header + HeaderNameLength) + ReadLength(bytes, (int)header + HeaderExtraLength);
        return data <= bytes.Length ? data : null;
    }

    /// <summary>The number stands in the list, and in the header or, when the header leaves it open, behind the data.</summary>
    private static void Write(byte[] bytes, int line, uint checksum)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(line + ListChecksum), checksum);
        int header = (int)ReadSize(bytes, line + ListHeaderPlace);
        if ((ReadLength(bytes, header + HeaderFlags) & ChecksumFollowsData) == 0)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(header + HeaderChecksum), checksum);
            return;
        }

        int behind = DataPlace(bytes, line)!.Value + (int)ReadSize(bytes, line + ListPackedSize);
        bool hasMark = behind + MarkLength <= bytes.Length && bytes.AsSpan(behind, MarkLength).SequenceEqual("PK\u0007\u0008"u8);
        int place = hasMark ? behind + MarkLength : behind;
        if (place + sizeof(uint) <= bytes.Length)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(place), checksum);
        }
    }

    private static uint ReadSize(byte[] bytes, int place) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(place));

    private static int ReadLength(byte[] bytes, int place) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(place));
}
