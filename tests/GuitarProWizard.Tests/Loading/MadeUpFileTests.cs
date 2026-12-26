using System.IO.Compression;
using System.Text;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>
/// Made-up files that would keep alphaTab busy for ever or fill the memory are refused before it reads them. The files are only checked here, never
/// loaded: without the check some would not end.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MadeUpFileTests
{
    private const int Block = 4096;
    private const int Entry = 2 * Block;

    /// <summary>A "BCFS" file with one file entry in its second block: its stated size and its block list.</summary>
    private static byte[] Container(int size, params int[] blocks)
    {
        var data = new byte[4 * Block];
        BitConverter.GetBytes(2).CopyTo(data, Entry);
        BitConverter.GetBytes(size).CopyTo(data, Entry + 0x8C);
        for (int index = 0; index < blocks.Length; index++)
        {
            BitConverter.GetBytes(blocks[index]).CopyTo(data, Entry + 0x94 + (4 * index));
        }

        return [.. "BCFS"u8, .. data];
    }

    private static byte[] Xml(string inside) => Encoding.UTF8.GetBytes($"<?xml version=\"1.0\"?><song><part>{inside}</part></song>");

    private static byte[] GuitarProWith(string entryName, byte[] content)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = zip.CreateEntry(entryName).Open();
            entry.Write(content);
        }

        return output.ToArray();
    }

    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(0, 3, 3)]
    [InlineData(int.MaxValue, 3, 0)]
    public void ABlockListThatGoesRoundOrLies_IsRefused(int size, int first, int second)
    {
        byte[] file = Container(size, first, second);

        Assert.Throws<InvalidDataException>(() => NestingGuard.Check(file));
        Assert.Throws<InvalidDataException>(() => NestingGuard.Check(RseMixTests.Compressed(file)));
    }

    [Fact]
    public void ABlockListThatLeavesTheFile_IsReadAsBefore() => NestingGuard.Check(Container(10, 999));

    [Fact]
    public void ARealContainer_IsAccepted()
    {
        byte[] file = RseMixTests.ContainerOf(Encoding.UTF8.GetBytes("<GPIF>" + new string(' ', 3 * Block) + "</GPIF>"));

        NestingGuard.Check(file);
        NestingGuard.Check(RseMixTests.Compressed(file));
    }

    [Theory]
    [InlineData("<staves>2000000000</staves>")]
    [InlineData("<staves><!-- two -->2000000000</staves>")]
    [InlineData("<staves> &#50;000000000 </staves>")]
    [InlineData("<a:staves>21</a:staves>")]
    [InlineData("<frame><frame-strings>2000000000</frame-strings></frame>")]
    [InlineData("<Diagram stringCount=\"2000000000\" />")]
    [InlineData("<note><staff>21</staff></note>")]
    [InlineData("<clef number=\"21\"><sign>G</sign></clef>")]
    [InlineData("<staff-details number='2000000000'></staff-details>")]
    [InlineData("<note><voice>101</voice></note>")]
    public void ACountNoSongHas_IsRefused(string inside)
    {
        Assert.Throws<InvalidDataException>(() => NestingGuard.Check(Xml(inside)));
        Assert.Throws<InvalidDataException>(() => NestingGuard.Check(GuitarProWith("Content/score.gpif", Xml(inside))));
    }

    [Fact]
    public void ACountInTheSongOfAContainer_IsRefused()
    {
        byte[] file = RseMixTests.ContainerOf(Xml("<Diagram stringCount=\"2000000000\" />"));

        Assert.Throws<InvalidDataException>(() => NestingGuard.Check(file));
    }

    [Fact]
    public void TheCountsOfRealSongs_AreAccepted() => NestingGuard.Check(Xml(
        "<staves>2</staves><clef number=\"2\"/><staff-details number=\"2\"></staff-details><note><voice>8</voice><staff>2</staff></note>"
        + "<note><voice>100</voice></note><Diagram stringCount=\"7\"/><frame><frame-strings>7</frame-strings></frame><measure number=\"500\"/>"));

    [Theory]
    [InlineData(new byte[] { 0x7F, 0xFF, 0xFF, 0xFF })]
    [InlineData(new byte[] { 0, 0, 0, 1, 0, 0x7F, 0xFF, 0xFF, 0xFF })]
    public void APartConfigurationWithMoreViewsThanItsBytes_IsRefused(byte[] content)
    {
        byte[] file = GuitarProWith("Content/PartConfiguration", content);

        Assert.Throws<InvalidDataException>(() => NestingGuard.Check(file));
    }

    [Fact]
    public void ARealGuitarProFile_IsAccepted() =>
        NestingGuard.Check(TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 3)));
}
