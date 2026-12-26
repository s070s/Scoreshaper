using System.IO.Compression;
using System.Runtime;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The quiet region belongs to the whole program, so these tests run alone: a big song opened beside them would start or end one.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public class QuietRegionCollection
{
    public const string Name = "Quiet region";
}

[Collection(QuietRegionCollection.Name)]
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
    public void RegionBytesFor_SmallSongsAndSizesNoSongHas_AreZero_RealBigSongsGetTheirRegion()
    {
        Assert.Equal(0, BigLoadMemory.RegionBytesFor(BigLoadMemory.SmallestUnpackedBytes - 1));
        Assert.Equal(0, BigLoadMemory.RegionBytesFor(NestingGuard.LargestUnpackedGpx + 1L));
        Assert.Equal(0, BigLoadMemory.RegionBytesFor(-1));
        // A 36 MB song (a real one from the Metal library) must keep its region, whatever size its file has.
        Assert.Equal(36L * 36 * 1024 * 1024, BigLoadMemory.RegionBytesFor(36L * 1024 * 1024));
        Assert.Equal(2L * 1024 * 1024 * 1024, BigLoadMemory.RegionBytesFor(NestingGuard.LargestUnpackedGpx));
    }

    [Fact]
    public void StartFor_AFileThatOnlyClaimsAHugeSize_StartsNothing()
    {
        // "BCFZ" and a claimed unpacked size of 1 GB in a file of 8 bytes.
        byte[] crafted = [(byte)'B', (byte)'C', (byte)'F', (byte)'Z', 0, 0, 0, 0x40];

        using (BigLoadMemory.StartFor(crafted))
        {
            Assert.NotEqual(GCLatencyMode.NoGCRegion, GCSettings.LatencyMode);
        }
    }

    [Fact]
    public void StartFor_WhileASongPlaysInSustainedLowLatency_StartsNothing()
    {
        byte[] file = ZipWith("Content/score.gpif", new string('a', BigXmlBytes));
        var before = GCSettings.LatencyMode;
        Assert.True(GcLatency.TrySet(GCLatencyMode.SustainedLowLatency));
        Assert.Equal(GCLatencyMode.SustainedLowLatency, GCSettings.LatencyMode);
        try
        {
            using (BigLoadMemory.StartFor(file))
            {
                // Without the skip the region would start (or be refused) and the mode would change.
                Assert.Equal(GCLatencyMode.SustainedLowLatency, GCSettings.LatencyMode);
            }
        }
        finally
        {
            _ = GcLatency.TrySet(GcLatency.RestoreTargetFor(before));
        }
    }

    [Fact]
    public void TrySet_WhileARegionIsActive_ReturnsFalseAndDoesNotThrow()
    {
        // A thread of the test program can use the region up at any moment, which ends it: such a try says nothing and is made again.
        const int mostTries = 50;
        for (int attempt = 0; attempt < mostTries; attempt++)
        {
            Assert.True(GC.TryStartNoGCRegion(64L * 1024 * 1024));
            bool wasSet = GcLatency.TrySet(GCLatencyMode.SustainedLowLatency);
            if (GCSettings.LatencyMode == GCLatencyMode.NoGCRegion)
            {
                GC.EndNoGCRegion();
                Assert.False(wasSet);
                return;
            }
        }

        Assert.Fail("The region never lasted until the end of a try.");
    }

    [Fact]
    public void RestoreTargetFor_NeverNamesNoGCRegion()
    {
        Assert.Equal(GCLatencyMode.Interactive, GcLatency.RestoreTargetFor(GCLatencyMode.NoGCRegion));
        Assert.Equal(GCLatencyMode.Batch, GcLatency.RestoreTargetFor(GCLatencyMode.Batch));
        Assert.Equal(GCLatencyMode.SustainedLowLatency, GcLatency.RestoreTargetFor(GCLatencyMode.SustainedLowLatency));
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
