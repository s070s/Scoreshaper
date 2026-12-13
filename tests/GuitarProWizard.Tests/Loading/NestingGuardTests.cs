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
}
