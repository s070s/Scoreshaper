using System.IO.Compression;
using System.Text;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab reads XML (Guitar Pro 6-8 and MusicXML) by calling itself once per nesting level, so a damaged file that
/// nests very deeply ends the whole program with a stack overflow, which no error handling can catch. Such files are
/// refused before alphaTab reads them.
/// </summary>
public static class NestingGuard
{
    /// <summary>Real Guitar Pro files nest about 15 levels deep; binary parts of a .gpx add a few false levels.</summary>
    private const int MostXmlLevels = 1000;
    private const int ReadBlockCharacters = 64 * 1024;

    /// <summary>Real .gpx files unpack to a few MB; alphaTab would try to hold a bigger one in memory.</summary>
    private const int LargestUnpackedGpx = 200 * 1024 * 1024;
    private static readonly string TooDeepMessage = ReadFailures.DamagedBecause("it is nested too deeply to be read safely");

    public static void Check(byte[] bytes)
    {
        if (FileSignatures.IsZip(bytes))
        {
            CheckZipEntries(bytes);
            return;
        }

        if (FileSignatures.IsPackedGpx(bytes))
        {
            CheckXmlText(UnpackGpx(bytes));
            return;
        }

        if (FileSignatures.StartsWith(bytes, "BCFS") || FileSignatures.StartsWith(bytes, "<")
            || FileSignatures.StartsWith(bytes, "\uFEFF"))
        {
            CheckXmlText(bytes);
        }
    }

    private static void CheckZipEntries(byte[] bytes)
    {
        ZipArchive archive;
        try
        {
            archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        }
        catch (InvalidDataException)
        {
            // Not a readable zip; alphaTab will report the file as unreadable.
            return;
        }

        using (archive)
        {
            // Only the XML entries: audio and images in Guitar Pro 8 files are not read as text.
            var xmlEntries = archive.Entries.Where(entry =>
                entry.FullName.EndsWith(".gpif", StringComparison.OrdinalIgnoreCase)
                || entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));
            foreach (var entry in xmlEntries)
            {
                using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
                CheckXmlText(reader);
            }
        }
    }

    private static void CheckXmlText(byte[] text) => CheckXmlText(new StreamReader(new MemoryStream(text), Encoding.UTF8));

    /// <summary>Counts opening and closing tags in one pass, without building the XML. Reads big blocks: one call for each character was as slow as the whole unzip.</summary>
    private static void CheckXmlText(TextReader reader)
    {
        var block = new char[ReadBlockCharacters];
        int depth = 0;
        // The character before the block's first one; a tag mark can be cut between two blocks.
        int previous = -1;
        int count;
        while ((count = reader.Read(block, 0, block.Length)) > 0)
        {
            foreach (char current in block.AsSpan(0, count))
            {
                bool opensTag = previous == '<' && current != '/' && current != '?' && current != '!';
                bool closesTag = (previous == '<' && current == '/') || (previous == '/' && current == '>');
                depth += opensTag ? 1 : closesTag ? -1 : 0;
                if (depth > MostXmlLevels)
                {
                    throw new InvalidDataException(TooDeepMessage);
                }

                previous = current;
            }
        }
    }

    /// <summary>
    /// Unpacks a Guitar Pro 6 (.gpx) file: "BCFZ", the unpacked length, then bit-packed chunks that either hold up to 3
    /// new bytes or copy earlier bytes (the same steps as alphaTab's own reader).
    /// </summary>
    private static byte[] UnpackGpx(byte[] bytes)
    {
        const int HeaderLength = 8;
        if (bytes.Length < HeaderLength)
        {
            return [];
        }

        int expectedLength = BitConverter.ToInt32(bytes, 4);
        if (expectedLength < 0 || expectedLength > LargestUnpackedGpx)
        {
            throw new InvalidDataException(ReadFailures.DamagedBecause("it unpacks to more data than a song can hold"));
        }

        var bits = new BitReader(bytes, HeaderLength);
        var unpacked = new List<byte>(expectedLength);
        while (unpacked.Count < expectedLength && !bits.AtEnd)
        {
            bool copiesEarlierBytes = bits.ReadBits(1) == 1;
            if (copiesEarlierBytes)
            {
                CopyEarlierBytes(bits, unpacked);
                continue;
            }

            int newBytes = bits.ReadBitsReversed(2);
            for (int index = 0; index < newBytes && !bits.AtEnd; index++)
            {
                unpacked.Add((byte)bits.ReadBits(8));
            }
        }

        return [.. unpacked];
    }

    private static void CopyEarlierBytes(BitReader bits, List<byte> unpacked)
    {
        int wordSize = bits.ReadBits(4);
        int offset = bits.ReadBitsReversed(wordSize);
        int size = bits.ReadBitsReversed(wordSize);
        int start = unpacked.Count - offset;
        if (offset == 0 || start < 0)
        {
            throw new InvalidDataException(ReadFailures.Damaged);
        }

        int count = Math.Min(offset, size);
        for (int index = 0; index < count; index++)
        {
            unpacked.Add(unpacked[start + index]);
        }
    }

    /// <summary>Reads bits from the highest bit of each byte down, like alphaTab's BitReader; past the end it reads 0.</summary>
    private sealed class BitReader(byte[] bytes, int startByte)
    {
        private long position = (long)startByte * 8;

        public bool AtEnd => position >= (long)bytes.Length * 8;

        public int ReadBits(int count)
        {
            int value = 0;
            for (int index = 0; index < count; index++)
            {
                value = (value << 1) | ReadBit();
            }

            return value;
        }

        public int ReadBitsReversed(int count)
        {
            int value = 0;
            for (int index = 0; index < count; index++)
            {
                value |= ReadBit() << index;
            }

            return value;
        }

        private int ReadBit()
        {
            if (AtEnd)
            {
                // alphaTab stops quietly at the end of a cut-off file, so the check does too.
                return 0;
            }

            int bit = (bytes[position / 8] >> (7 - (int)(position % 8))) & 1;
            position++;
            return bit;
        }
    }
}
