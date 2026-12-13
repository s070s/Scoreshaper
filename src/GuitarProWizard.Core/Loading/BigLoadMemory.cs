using System.IO.Compression;
using System.Runtime;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Keeps the garbage collector quiet while alphaTab reads a big song. alphaTab builds the whole XML tree of a song before it
/// turns it into notes, so a 36 MB Guitar Pro file makes the collector copy and mark ever more live data for 2 seconds (measured:
/// 3.0 s with the collector running, 0.9 s without). A "no GC region" reserves the memory for the load up front instead, and the
/// memory is returned with one collection when the load is over. Small songs and every file that is not a big XML song skip all of this.
/// </summary>
public sealed class BigLoadMemory : IDisposable
{
    /// <summary>Songs that unpack to less than this load fast enough with the normal collector (real songs unpack to well under 1 MB).</summary>
    public const long SmallestUnpackedBytes = 4L * 1024 * 1024;
    /// <summary>Measured: alphaTab allocates about 32 bytes for each unpacked byte; the factor leaves room for the slower files.</summary>
    private const long AllocatedPerUnpackedByte = 36;
    /// <summary>The most memory one load reserves; a bigger song starts the normal collector again when this is used up.</summary>
    private const long LargestRegionBytes = 2L * 1024 * 1024 * 1024;

    private bool isBigSong;
    private bool regionStarted;

    private BigLoadMemory()
    {
    }

    /// <summary>Starts the quiet region when the song is big and the runtime accepts the size; otherwise does nothing.</summary>
    public static BigLoadMemory StartFor(byte[] songBytes)
    {
        var memory = new BigLoadMemory();
        long regionBytes = RegionBytesFor(UnpackedBytes(songBytes));
        // A song is playing: the sound thread holds the collector in sustained low latency, and a quiet region would end that (or be refused).
        if (regionBytes == 0 || GCSettings.LatencyMode == GCLatencyMode.SustainedLowLatency)
        {
            return memory;
        }

        memory.isBigSong = true;
        memory.regionStarted = TryStartRegion(regionBytes);
        PerfLog.Write(PerfLog.LoadKind, memory.regionStarted ? "Big song: the quiet region started" : "Big song: the runtime refused the quiet region", 0);
        return memory;
    }

    /// <summary>
    /// Ends the region (also when it was already ended because the load used more than reserved) and returns the memory. A big song whose region the
    /// runtime refused gives its memory back too: its load then ran with the normal collector, which keeps what it had reserved (measured: 1.3 GB at the open).
    /// </summary>
    public void Dispose()
    {
        if (!isBigSong)
        {
            return;
        }

        isBigSong = false;
        if (regionStarted)
        {
            regionStarted = false;
            EndRegion();
        }

        // One aggressive compacting pass gives the load's memory back at once (measured: the working set falls from 3.7 GB after four opens to
        // 190 MB; with a normal pass the server collector keeps what it had reserved).
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }

    /// <summary>
    /// The memory to reserve for a song of this unpacked size; 0 for a small song and for a size no song has. A song never unpacks to more than
    /// NestingGuard allows: a file that only claims it, such as a crafted or damaged one, must not make the program reserve gigabytes. It is then read
    /// with the normal collector, and alphaTab reports what is wrong. A cap by the real file size would also cut real big songs, which unpack to 10 times their size or more.
    /// </summary>
    public static long RegionBytesFor(long unpackedBytes)
    {
        if (unpackedBytes < SmallestUnpackedBytes || unpackedBytes > NestingGuard.LargestUnpackedGpx)
        {
            return 0;
        }

        return Math.Min(unpackedBytes * AllocatedPerUnpackedByte, LargestRegionBytes);
    }

    private static void EndRegion()
    {
        if (GCSettings.LatencyMode != GCLatencyMode.NoGCRegion)
        {
            return;
        }

        try
        {
            GC.EndNoGCRegion();
        }
        catch (InvalidOperationException)
        {
            // Another thread used up the reserved memory between the check and this call, which ended the region already.
        }
    }

    private static bool TryStartRegion(long regionBytes)
    {
        try
        {
            return GC.TryStartNoGCRegion(regionBytes);
        }
        catch (ArgumentOutOfRangeException)
        {
            // The runtime refuses a size above what it can reserve; the song then loads with the normal collector.
            return false;
        }
        catch (InvalidOperationException)
        {
            // A region is already running (another part of the program started one).
            return false;
        }
    }

    /// <summary>The unpacked size of the song's XML, read from the zip's file list or the .gpx header; 0 for every other file (no unpacking needed to know).</summary>
    public static long UnpackedBytes(byte[] songBytes)
    {
        if (FileSignatures.IsPackedGpx(songBytes))
        {
            return songBytes.Length >= 8 ? BitConverter.ToInt32(songBytes, 4) : 0;
        }

        if (!FileSignatures.IsZip(songBytes))
        {
            return 0;
        }

        try
        {
            using var archive = new ZipArchive(new MemoryStream(songBytes), ZipArchiveMode.Read);
            return archive.Entries
                .Where(entry => entry.FullName.EndsWith(".gpif", StringComparison.OrdinalIgnoreCase) || entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                .Sum(entry => entry.Length);
        }
        catch (InvalidDataException)
        {
            // Not a readable zip; alphaTab reports it.
            return 0;
        }
    }
}
