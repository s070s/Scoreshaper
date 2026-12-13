using System.IO.Compression;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Batch;

/// <summary>
/// Lets songs run at the same time only while their estimated memory fits a budget. A big song (a Guitar Pro file whose XML
/// unpacks to tens of MB) needs about a GB while it loads and is written, so the biggest songs run alone and the small
/// ones run side by side. A song bigger than the whole budget still runs, but only when nothing else is running.
/// </summary>
public sealed class SongMemoryBudget(long budgetBytes)
{
    /// <summary>Memory every song needs whatever its size (settings, the parts built from it, the output).</summary>
    private const long BaseBytes = 8L * 1024 * 1024;
    /// <summary>
    /// Measured peak working set of one song alone (reading it, writing it and reading the output again to check it) for each
    /// byte of XML: 937 MB for a Guitar Pro file with 20 MB of XML, 470 MB for the 8.5 MB of XML a 172 KB .gp5 is written as.
    /// </summary>
    private const long BytesPerUnpackedByte = 40;
    /// <summary>The XML of the Guitar Pro 7 output of an old binary song (.gp3, .gp4, .gp5): measured 49 times the size of the file.</summary>
    private const long XmlBytesPerBinaryFileByte = 50;
    /// <summary>How often a waiting song looks at the stop request.</summary>
    private static readonly TimeSpan WaitSlice = TimeSpan.FromMilliseconds(250);
    private const int GpxHeaderBytes = 8;

    private readonly object gate = new();
    private long inFlight;

    /// <summary>The estimated peak memory of one song: from the unpacked size in the zip's file list, or the file size.</summary>
    public static long WeightOf(string path)
    {
        try
        {
            return BaseBytes + BytesPerUnpackedByte * UnpackedBytesOfFile(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // The song fails later with its own reason; here it only needs a weight.
            return BaseBytes;
        }
    }

    /// <summary>Reads only the file list of a zip (or the header of a .gpx), never the whole file.</summary>
    private static long UnpackedBytesOfFile(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        byte[] header = new byte[GpxHeaderBytes];
        int read = stream.ReadAtLeast(header, GpxHeaderBytes, throwOnEndOfStream: false);
        if (read < 4)
        {
            return stream.Length * XmlBytesPerBinaryFileByte;
        }

        if (FileSignatures.IsPackedGpx(header))
        {
            return read >= GpxHeaderBytes ? BitConverter.ToInt32(header, 4) : 0;
        }

        if (!FileSignatures.IsZip(header))
        {
            return stream.Length * XmlBytesPerBinaryFileByte;
        }

        stream.Position = 0;
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        // Only the XML is parsed into notes; recorded audio inside the file is not.
        return archive.Entries
            .Where(entry => entry.FullName.EndsWith(".gpif", StringComparison.OrdinalIgnoreCase) || entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            .Sum(entry => entry.Length);
    }

    /// <summary>Waits until the weight fits (or nothing else runs); stops waiting when the run is stopped.</summary>
    public void Enter(long weight, CancellationToken token)
    {
        lock (gate)
        {
            while (inFlight > 0 && inFlight + weight > budgetBytes && !token.IsCancellationRequested)
            {
                Monitor.Wait(gate, WaitSlice);
            }

            inFlight += weight;
        }
    }

    public void Leave(long weight)
    {
        lock (gate)
        {
            inFlight -= weight;
            Monitor.PulseAll(gate);
        }
    }
}
