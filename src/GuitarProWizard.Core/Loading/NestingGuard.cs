using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab reads XML (Guitar Pro 6-8 and MusicXML) by calling itself once per nesting level, so a damaged file that
/// nests very deeply ends the whole program with a stack overflow, which no error handling can catch. alphaTab also keeps
/// every unpacked entry of a zip in memory. Both kinds of file are refused before alphaTab reads them, and so are made-up
/// block lists of a .gpx (<see cref="GpxBlockGuard"/>) and counts that no song has (<see cref="XmlCountLimits"/>).
/// </summary>
public static class NestingGuard
{
    /// <summary>Real Guitar Pro files nest about 15 levels deep; binary parts of a .gpx add a few false levels.</summary>
    private const int MostXmlLevels = 1000;
    private const int ReadBlockCharacters = 64 * 1024;

    /// <summary>Real .gpx files unpack to a few MB; alphaTab would try to hold a bigger one in memory.</summary>
    public const int LargestUnpackedGpx = 200 * 1024 * 1024;

    // A packed .gpx begins with its mark and the unpacked length.
    private const int GpxLengthOffset = 4;
    private const int GpxHeaderLength = 8;

    /// <summary>For all entries of a zip together. A song file has at most 200 MB (recorded audio hardly shrinks), so real songs stay well below.</summary>
    public const long LargestUnpackedZip = 512L * 1024 * 1024;

    private const int Utf32LittleEndian = 12000;
    // The length of "FICHIER GUITAR PRO ", which alphaTab's reader for Guitar Pro 3 to 5 asks for.
    private const int OldGuitarProMarkLength = 19;
    private const string PartConfigurationName = "PartConfiguration";
    private static readonly string TooDeepMessage = ReadFailures.DamagedBecause("it is nested too deeply to be read safely");

    public static void Check(byte[] bytes) => Check(bytes, LargestUnpackedZip);

    internal static void Check(byte[] bytes, long largestUnpackedZip)
    {
        if (IsKeptByTheOldGuitarProReader(bytes))
        {
            return;
        }

        if (FileSignatures.IsZip(bytes))
        {
            CheckZip(bytes, largestUnpackedZip);
        }

        if (FileSignatures.IsPackedGpx(bytes))
        {
            CheckContainer(UnpackGpx(bytes));
            return;
        }

        if (FileSignatures.StartsWith(bytes, "BCFS"))
        {
            CheckContainer(bytes);
            return;
        }

        // alphaTab reads everything else as one XML text in the end, whatever it starts with, a zip that does not start with an entry too.
        if (!FileSignatures.StartsWith(bytes, ZipContent.EntryMark))
        {
            CheckXmlText(bytes, isContainer: false);
        }
    }

    private static void CheckContainer(byte[] container)
    {
        CheckXmlText(container, isContainer: true);
        GpxBlockGuard.Check(container);
        // The counts are looked for in the song's text alone: the other files of the container are no XML that could be followed.
        if (ScoreText.TextOfContainer(container) is { } scoreText)
        {
            CheckXmlText(new StringReader(scoreText), isContainer: false);
        }
    }

    /// <summary>
    /// alphaTab hands a file on to its XML reader only when a reader says it is not its format. Its reader for Guitar Pro 3 to 5 says so
    /// only for a missing mark, so a file with the whole mark is never read as XML, and its binary content needs no check.
    /// </summary>
    private static bool IsKeptByTheOldGuitarProReader(byte[] bytes) =>
        FileSignatures.IsOldGuitarPro(bytes) && bytes[0] >= OldGuitarProMarkLength;

    private static void CheckZip(byte[] bytes, long largestUnpacked)
    {
        // The second try of ScoreReader unpacks what the file list names, which may be one entry many times over.
        if (ListedBytes(bytes, largestUnpacked) > largestUnpacked)
        {
            throw new InvalidDataException(ReadFailures.UnpacksTooBig);
        }

        var allowance = new Allowance(largestUnpacked);
        var namedByContainer = new HashSet<string>(StringComparer.Ordinal);
        // The list of contents first: it names the song, whatever the song's ending is.
        foreach (var part in ZipContent.PartsOf(bytes).OrderByDescending(part => part.Name == FileSignatures.ContainerEntry))
        {
            CheckPart(bytes, part, namedByContainer, allowance);
        }
    }

    private static void CheckPart(byte[] bytes, ZipPart part, HashSet<string> namedByContainer, Allowance allowance)
    {
        using var content = new CountedStream(ZipContent.Open(bytes, part), allowance);
        if (part.Name == FileSignatures.ContainerEntry)
        {
            string text = ReadContainer(content);
            CheckXmlText(new StringReader(text), isContainer: false);
            namedByContainer.UnionWith(FileSignatures.NamesInContainer(text));
        }
        else if (FileSignatures.IsScoreEntry(part.Name, namedByContainer))
        {
            CheckXmlText(new StreamReader(content, Encoding.UTF8), isContainer: false);
        }
        else if (part.Name.Split('/')[^1] == PartConfigurationName)
        {
            CheckPartConfiguration(content);
        }
        else
        {
            // Audio and images are not read as text, only counted.
            content.CopyTo(Stream.Null);
        }
    }

    /// <summary>
    /// The entry PartConfiguration of a .gp: the number of views, then for each view one byte, the number of its track groups and one byte for each.
    /// alphaTab makes as many as the numbers say, also past the end of the entry.
    /// </summary>
    private static void CheckPartConfiguration(Stream content)
    {
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        byte[] data = copy.ToArray();
        int at = 0;
        int views = ReadCount(data, ref at);
        for (int view = 0; view < views; view++)
        {
            at++;
            int groups = ReadCount(data, ref at);
            at += groups;
        }
    }

    /// <summary>The number at this place; 0 behind the end, where alphaTab reads a number below zero.</summary>
    private static int ReadCount(byte[] data, ref int at)
    {
        if (at + sizeof(int) > data.Length)
        {
            return 0;
        }

        int count = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(at));
        at += sizeof(int);
        if (count > data.Length - at)
        {
            throw new InvalidDataException(ReadFailures.Damaged);
        }

        return Math.Max(0, count);
    }

    private static string ReadContainer(Stream content)
    {
        var block = new char[FileSignatures.LongestContainer + 1];
        int length = new StreamReader(content, Encoding.UTF8).ReadBlock(block, 0, block.Length);
        return length <= FileSignatures.LongestContainer ? new string(block, 0, length) : throw new InvalidDataException(ReadFailures.Damaged);
    }

    /// <summary>What the file list says all entries unpack to; 0 when there is no readable list.</summary>
    private static long ListedBytes(byte[] bytes, long largestUnpacked)
    {
        try
        {
            using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            // Each size is capped first, so that invented huge sizes cannot overflow the sum.
            return archive.Entries.Sum(entry => Math.Min(entry.Length, largestUnpacked + 1));
        }
        catch (InvalidDataException)
        {
            return 0;
        }
    }

    private static void CheckXmlText(byte[] text, bool isContainer) => CheckXmlText(new StreamReader(new MemoryStream(text), Encoding.UTF8), isContainer);

    /// <summary>Counts opening and closing tags in one pass, without building the XML. Reads big blocks: one call for each character was as slow as the whole unzip.</summary>
    private static void CheckXmlText(TextReader reader, bool isContainer)
    {
        var block = new char[ReadBlockCharacters];
        var tags = new XmlTagDepth(countsSkippedTags: isContainer);
        var counts = isContainer ? null : new XmlCountLimits();
        int count;
        while ((count = reader.Read(block, 0, block.Length)) > 0)
        {
            foreach (char current in block.AsSpan(0, count))
            {
                if (tags.Read(current) > MostXmlLevels)
                {
                    throw new InvalidDataException(TooDeepMessage);
                }

                counts?.Read(current, tags.IsInTag, tags.IsInEndTag);
            }
        }

        // alphaTab reads a text with this mark as UTF-16, so what was counted here is not what it would read.
        if (reader is StreamReader { CurrentEncoding.CodePage: Utf32LittleEndian })
        {
            throw new InvalidDataException(ReadFailures.Damaged);
        }
    }

    /// <summary>True for a packed Guitar Pro 6 file that gives fewer bytes than its header says: its end is missing.</summary>
    internal static bool IsCutGpx(byte[] bytes)
    {
        if (!FileSignatures.IsPackedGpx(bytes))
        {
            return false;
        }

        try
        {
            return bytes.Length < GpxHeaderLength || UnpackGpx(bytes).Length < BitConverter.ToInt32(bytes, GpxLengthOffset);
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>
    /// Unpacks a Guitar Pro 6 (.gpx) file: "BCFZ", the unpacked length, then bit-packed chunks that either hold up to 3
    /// new bytes or copy earlier bytes (the same steps as alphaTab's own reader).
    /// </summary>
    internal static byte[] UnpackGpx(byte[] bytes)
    {
        if (bytes.Length < GpxHeaderLength)
        {
            return [];
        }

        int expectedLength = BitConverter.ToInt32(bytes, GpxLengthOffset);
        if (expectedLength < 0 || expectedLength > LargestUnpackedGpx)
        {
            throw new InvalidDataException(ReadFailures.UnpacksTooBig);
        }

        var bits = new BitReader(bytes, GpxHeaderLength);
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
        if (bits.RanOut)
        {
            // The file was cut inside this step: what came before it is all there is, as in the other steps.
            return;
        }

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

        /// <summary>True when a bit behind the end of the file was asked for.</summary>
        public bool RanOut { get; private set; }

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
                RanOut = true;
                return 0;
            }

            int bit = (bytes[position / 8] >> (7 - (int)(position % 8))) & 1;
            position++;
            return bit;
        }
    }
}
