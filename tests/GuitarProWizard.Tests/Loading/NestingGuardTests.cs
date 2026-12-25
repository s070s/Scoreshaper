using System.IO.Compression;
using System.Text;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Tests.Loading;

public class NestingGuardTests
{
    private const int DamagedDepth = 200_000;

    private static string NestedXml(int depth) =>
        "<?xml version=\"1.0\"?>" + string.Concat(Enumerable.Repeat("<a>", depth)) + string.Concat(Enumerable.Repeat("</a>", depth));

    private static byte[] ZipWith(string entryName, string text)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(archive.CreateEntry(entryName).Open());
            writer.Write(text);
        }

        return stream.ToArray();
    }

    /// <summary>Packs bytes the .gpx way using only "new bytes" chunks (3 bytes each), which the reader must accept.</summary>
    private static byte[] GpxWith(string text)
    {
        byte[] content = Encoding.UTF8.GetBytes("BCFS" + text);
        var bits = new List<int>();
        for (int start = 0; start < content.Length; start += 3)
        {
            int count = Math.Min(3, content.Length - start);
            bits.Add(0);
            bits.Add(count & 1);
            bits.Add((count >> 1) & 1);
            for (int index = start; index < start + count; index++)
            {
                bits.AddRange(Enumerable.Range(0, 8).Select(bit => (content[index] >> (7 - bit)) & 1));
            }
        }

        var packed = new byte[(bits.Count + 7) / 8];
        for (int index = 0; index < bits.Count; index++)
        {
            packed[index / 8] |= (byte)(bits[index] << (7 - index % 8));
        }

        return [.. Encoding.ASCII.GetBytes("BCFZ"), .. BitConverter.GetBytes(content.Length), .. packed];
    }

    [Fact]
    public void Check_RefusesDeeplyNestedGuitarPro7File()
    {
        byte[] file = ZipWith("Content/score.gpif", NestedXml(DamagedDepth));

        Assert.Throws<InvalidDataException>(() => NestingGuard.Check(file));
    }

    [Fact]
    public void Check_RefusesDeeplyNestedGuitarPro6File()
    {
        Assert.Throws<InvalidDataException>(() => NestingGuard.Check(GpxWith(NestedXml(5_000))));
    }

    [Fact]
    public void Check_AcceptsNormalFiles()
    {
        NestingGuard.Check(ZipWith("Content/score.gpif", NestedXml(20)));
        NestingGuard.Check(GpxWith(NestedXml(20)));
        NestingGuard.Check(TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 3)));
        // Binary entries (audio, images) are not read as XML.
        NestingGuard.Check(ZipWith("Content/Assets/audio.bin", string.Concat(Enumerable.Repeat("<x", 5_000))));
    }

    [Fact]
    public void Check_AcceptsLargeShallowFileThatIsReadInSeveralBlocks()
    {
        // Far more than one read block of text, with tag marks at every position of a block; the depth never passes 3.
        string siblings = string.Concat(Enumerable.Repeat("<b><c/></b>", 50_000));
        byte[] file = ZipWith("Content/score.gpif", "<a>" + siblings + "</a>");

        NestingGuard.Check(file);
    }

    [Theory]
    [InlineData(1000, false)]
    [InlineData(1001, true)]
    public void Check_RefusesOnlyAboveTheMostLevels(int depth, bool refused)
    {
        byte[] file = ZipWith("Content/score.gpif", "<?xml version=\"1.0\"?>" + string.Concat(Enumerable.Repeat("<a>", depth)));

        if (refused)
        {
            Assert.Throws<InvalidDataException>(() => NestingGuard.Check(file));
            return;
        }

        NestingGuard.Check(file);
    }

    private const string ContainerEntry = "META-INF/container.xml";

    private static string Container(string songName) =>
        $"<?xml version=\"1.0\"?><container><rootfiles><rootfile full-path=\"{songName}\"/></rootfiles></container>";

    private static byte[] ZipOfEntries(params (string Name, byte[] Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var entry = archive.CreateEntry(name).Open();
                entry.Write(content);
            }
        }

        return stream.ToArray();
    }

    private static int PlaceOf(byte[] file, ReadOnlySpan<byte> mark) => file.AsSpan().IndexOf(mark);

    /// <summary>The first entry says in both of its headers that it unpacks to 10 bytes.</summary>
    private static byte[] WithLiedSize(byte[] file)
    {
        const int LocalSizePlace = 22;
        const int ListedSizePlace = 24;
        BitConverter.GetBytes(10).CopyTo(file, LocalSizePlace);
        BitConverter.GetBytes(10).CopyTo(file, PlaceOf(file, "PK\u0001\u0002"u8) + ListedSizePlace);
        return file;
    }

    private static void AssertTooDeep(byte[] file) =>
        Assert.Contains("nested too deeply", Assert.Throws<InvalidDataException>(() => NestingGuard.Check(file)).Message);

    private static void AssertUnpacksTooBig(Action check) =>
        Assert.Contains("unpacks to more data", Assert.Throws<InvalidDataException>(check).Message);

    [Theory]
    [InlineData("\r\n")]
    [InlineData("  \t\n")]
    [InlineData("x")]
    [InlineData("PK")]
    public void Check_RefusesADeepTextThatDoesNotStartWithATag(string start)
    {
        AssertTooDeep(Encoding.UTF8.GetBytes(start + NestedXml(5_000)));
    }

    [Theory]
    [InlineData("utf-16")]
    [InlineData("utf-16BE")]
    public void Check_RefusesDeepUtf16Text(string encodingName)
    {
        var encoding = Encoding.GetEncoding(encodingName);

        AssertTooDeep([.. encoding.GetPreamble(), .. encoding.GetBytes(NestedXml(5_000))]);
    }

    [Theory]
    [InlineData("score.musicxml")]
    [InlineData("song.data")]
    public void Check_RefusesADeepSongOfACompressedMusicXmlFile_WhateverItsName(string songName)
    {
        byte[] file = ZipOfEntries(
            (songName, Encoding.UTF8.GetBytes(NestedXml(5_000))),
            (ContainerEntry, Encoding.UTF8.GetBytes(Container(songName))));

        AssertTooDeep(file);
    }

    [Theory]
    [InlineData("<a>/>")]
    [InlineData("<a></ ")]
    [InlineData("<a><!--</a>-->")]
    [InlineData("<a><![CDATA[</a>]]>")]
    [InlineData("<a b=\"/>\">")]
    [InlineData("<a><?x </a> ?>")]
    [InlineData("<a><!DOCTYPE x [</a>]>")]
    public void Check_CountsAClosingTagOnlyWhereOneIs(string level)
    {
        // "</ " is no closing tag either: alphaTab stops at it, so nothing behind it may lower the count.
        string text = level == "<a></ " ? string.Concat(Enumerable.Repeat("<a>x/>", 5_000)) : string.Concat(Enumerable.Repeat(level, 5_000));

        AssertTooDeep(ZipWith("Content/score.gpif", text));
    }

    [Fact]
    public void Check_AcceptsTagsInCommentsAndTexts_AndBinarySignsThatStartNoName()
    {
        string comments = "<a><!--" + string.Concat(Enumerable.Repeat("<b>", 5_000)) + "--><![CDATA[" + string.Concat(Enumerable.Repeat("<b>", 5_000)) + "]]></a>";

        NestingGuard.Check(ZipWith("Content/score.gpif", comments));
        NestingGuard.Check([.. "BINARY"u8, .. Enumerable.Repeat(new byte[] { (byte)'<', 0, 0, 0 }, 5_000).SelectMany(four => four)]);
    }

    [Fact]
    public void Check_RefusesADeepEntryThatIsListedAsSmall()
    {
        AssertTooDeep(WithLiedSize(ZipWith("Content/score.gpif", NestedXml(5_000))));
    }

    [Fact]
    public void Load_ChecksTheNamesOfTheFileList_BeforeTheSecondTry()
    {
        // The local header names the entry "Content/scorf.gpif", the file list "Content/score.gpif".
        byte[] file = ZipWith("Content/score.gpif", NestedXml(1_500));
        file[PlaceOf(file, "score.gpif"u8) + 4] = (byte)'f';

        var error = Assert.Throws<InvalidDataException>(() => ScoreReader.Load(file));

        Assert.Contains("nested too deeply", error.Message);
    }

    [Theory]
    [InlineData("song.mxl", "score.musicxml", true)]
    [InlineData("song.capx", "score.xml", true)]
    [InlineData("song.gp", "Content/score.gpif", true)]
    [InlineData("song.mscz", "score.xml", false)]
    [InlineData("song.zip", "score.musicxml", false)]
    public void Describe_CallsADamagedZipASongOnlyByItsScoreAndEnding(string fileName, string entryName, bool isSong)
    {
        using var temp = new TempFolder("zipkind");
        string path = Path.Combine(temp.Path, fileName);
        File.WriteAllBytes(path, ZipWith(entryName, "<a/>"));

        string sentence = ReadFailures.Describe(new InvalidOperationException("unreadable"), path);

        Assert.Equal(isSong ? ReadFailures.Damaged : ReadFailures.NotASong(""), sentence);
    }

    [Fact]
    public void Check_CountsTheUnpackedBytesOfAllEntries()
    {
        var entries = Enumerable.Range(0, 10).Select(number => ($"Content/Assets/{number}.ogg", new byte[1_000]));
        byte[] file = ZipOfEntries([("Content/score.gpif", "<a/>"u8.ToArray()), .. entries]);

        AssertUnpacksTooBig(() => NestingGuard.Check(file, 5_000));
        NestingGuard.Check(file, 20_000);
    }

    [Fact]
    public void Check_CountsWhatIsUnpacked_NotWhatTheFileListSays()
    {
        byte[] file = WithLiedSize(ZipOfEntries(("Content/Assets/a.ogg", new byte[10_000])));

        AssertUnpacksTooBig(() => NestingGuard.Check(file, 5_000));
    }

    [Fact]
    public void Check_RefusesAFileListThatNamesOneEntryManyTimes()
    {
        byte[] single = ZipOfEntries(("Content/Assets/a.ogg", new byte[1_000]));
        int listStart = PlaceOf(single, "PK\u0001\u0002"u8);
        int listEnd = PlaceOf(single, "PK\u0005\u0006"u8);
        byte[] record = single[listStart..listEnd];
        byte[] end = single[listEnd..];
        BitConverter.GetBytes((ushort)10).CopyTo(end, 8);
        BitConverter.GetBytes((ushort)10).CopyTo(end, 10);
        BitConverter.GetBytes(record.Length * 10).CopyTo(end, 12);
        byte[] file = [.. single[..listStart], .. Enumerable.Repeat(record, 10).SelectMany(bytes => bytes), .. end];

        AssertUnpacksTooBig(() => NestingGuard.Check(file, 5_000));
    }

    [Fact]
    public void Check_RefusesASmallArchiveThatUnpacksAboveTheLimit()
    {
        var block = new byte[1024 * 1024];
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            for (int number = 0; number < 6; number++)
            {
                using var entry = archive.CreateEntry($"Content/Assets/{number}.ogg", CompressionLevel.Fastest).Open();
                for (int megabyte = 0; megabyte < 100; megabyte++)
                {
                    entry.Write(block);
                }
            }
        }

        byte[] file = stream.ToArray();

        Assert.True(file.Length < 10 * 1024 * 1024, $"{file.Length} bytes");
        AssertUnpacksTooBig(() => NestingGuard.Check(file));
    }

    [Theory]
    // alphaTab's reader for Guitar Pro 3 to 5 takes a file with the whole mark and never hands it on; with a shorter one it does.
    [InlineData((char)24, false)]
    [InlineData((char)0, true)]
    public void Check_ReadsAnOldGuitarProFileAsTextOnlyWhenAlphaTabWould(char markLength, bool refused)
    {
        byte[] file = Encoding.UTF8.GetBytes($"{markLength}FICHIER GUITAR PRO v5.00" + NestedXml(5_000));

        if (refused)
        {
            AssertTooDeep(file);
            return;
        }

        NestingGuard.Check(file);
    }
}
