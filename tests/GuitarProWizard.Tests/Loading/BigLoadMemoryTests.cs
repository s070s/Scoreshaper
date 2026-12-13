using System.IO.Compression;
using System.Runtime;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Tests.Loading;

public class BigLoadMemoryTests
{
    private const int BigXmlBytes = 5 * 1024 * 1024;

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

    [Fact]
    public void UnpackedBytes_ReadsTheSizeOfTheXmlEntryFromTheZip()
    {
        byte[] file = ZipWith("Content/score.gpif", new string('a', BigXmlBytes));

        Assert.Equal(BigXmlBytes, BigLoadMemory.UnpackedBytes(file));
    }

    [Fact]
    public void UnpackedBytes_IsZeroForFilesWithoutBigXml()
    {
        Assert.Equal(0, BigLoadMemory.UnpackedBytes(ZipWith("Content/Assets/audio.bin", new string('a', BigXmlBytes))));
        Assert.Equal(0, BigLoadMemory.UnpackedBytes([0x4D, 0x54, 0x68, 0x64, 0, 0, 0, 6]));
        Assert.Equal(0, BigLoadMemory.UnpackedBytes([]));
    }

    [Fact]
    public void StartFor_SmallSongStartsNothing()
    {
        byte[] file = ZipWith("Content/score.gpif", "<GPIF/>");

        using (BigLoadMemory.StartFor(file))
        {
            Assert.NotEqual(GCLatencyMode.NoGCRegion, GCSettings.LatencyMode);
        }
    }

    [Fact]
    public void StartFor_BigSongEndsItsRegionOnDispose()
    {
        byte[] file = ZipWith("Content/score.gpif", new string('a', BigXmlBytes));

        using (BigLoadMemory.StartFor(file))
        {
        }

        Assert.NotEqual(GCLatencyMode.NoGCRegion, GCSettings.LatencyMode);
    }

    [Fact]
    public void StartFor_BigSongEndsItsRegionWhenTheLoadThrows()
    {
        byte[] file = ZipWith("Content/score.gpif", new string('a', BigXmlBytes));

        Action failingLoad = () =>
        {
            using var memory = BigLoadMemory.StartFor(file);
            throw new InvalidDataException("damaged");
        };

        Assert.Throws<InvalidDataException>(failingLoad);

        Assert.NotEqual(GCLatencyMode.NoGCRegion, GCSettings.LatencyMode);
    }
}
