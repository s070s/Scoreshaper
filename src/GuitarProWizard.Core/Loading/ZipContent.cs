using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace GuitarProWizard.Core.Loading;

internal sealed record ZipPart(string Name, bool IsDeflated, int Start, int StoredLength);

/// <summary>The entries of a zip read by the header in front of each one, the way alphaTab reads them.</summary>
internal static class ZipContent
{
    // The fixed part of the header in front of each entry of a zip, and where its values stand in it.
    internal const string EntryMark = "PK\u0003\u0004";
    private const int LocalHeaderLength = 30;
    private const int MethodPlace = 8;
    private const int UnpackedSizePlace = 22;
    private const int NameLengthPlace = 26;
    private const int ExtraLengthPlace = 28;
    private const int Stored = 0;
    private const int Deflated = 8;

    /// <summary>
    /// The entries as alphaTab finds them: by the header in front of each one, not by the file list at the end of the zip.
    /// Every place that looks like a header is taken, so none that alphaTab reads is left out.
    /// </summary>
    internal static List<ZipPart> PartsOf(byte[] bytes)
    {
        var parts = new List<ZipPart>();
        int from = 0;
        int found;
        while ((found = bytes.AsSpan(from).IndexOf("PK\u0003\u0004"u8)) >= 0)
        {
            int header = from + found;
            from = header + 1;
            if (PartAt(bytes, header) is { } part)
            {
                parts.Add(part);
            }
        }

        return parts;
    }

    /// <summary>The entry of the header at this place; null when the header is cut off or its way of packing is one alphaTab stops at.</summary>
    private static ZipPart? PartAt(byte[] bytes, int header)
    {
        if (header + LocalHeaderLength > bytes.Length)
        {
            return null;
        }

        var fixedPart = bytes.AsSpan(header, LocalHeaderLength);
        int method = BinaryPrimitives.ReadUInt16LittleEndian(fixedPart[MethodPlace..]);
        int nameLength = BinaryPrimitives.ReadUInt16LittleEndian(fixedPart[NameLengthPlace..]);
        int start = header + LocalHeaderLength + nameLength + BinaryPrimitives.ReadUInt16LittleEndian(fixedPart[ExtraLengthPlace..]);
        if (method is not (Stored or Deflated) || start > bytes.Length)
        {
            return null;
        }

        string name = Encoding.UTF8.GetString(bytes, header + LocalHeaderLength, nameLength);
        uint size = BinaryPrimitives.ReadUInt32LittleEndian(fixedPart[UnpackedSizePlace..]);
        return new ZipPart(name, method == Deflated, start, (int)Math.Min(size, bytes.Length - start));
    }

    /// <summary>A packed entry is unpacked to where its packed data ends, whatever size its header or the file list gives.</summary>
    internal static Stream Open(byte[] bytes, ZipPart part) => part.IsDeflated
        ? new DeflateStream(new MemoryStream(bytes, part.Start, bytes.Length - part.Start), CompressionMode.Decompress)
        : new MemoryStream(bytes, part.Start, part.StoredLength);
}

/// <summary>The bytes that may still be unpacked from one zip.</summary>
internal sealed class Allowance(long bytes)
{
    private long left = bytes;

    public void Take(int count)
    {
        left -= count;
        if (left < 0)
        {
            throw new InvalidDataException(ReadFailures.UnpacksTooBig);
        }
    }
}

/// <summary>An entry of a zip while it is unpacked: every byte is counted, and damaged packed data ends it.</summary>
internal sealed class CountedStream(Stream content, Allowance allowance) : Stream
{
    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override int Read(byte[] buffer, int offset, int count)
    {
        int read = ReadOrEnd(buffer, offset, count);
        allowance.Take(read);
        return read;
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        content.Dispose();
        base.Dispose(disposing);
    }

    private int ReadOrEnd(byte[] buffer, int offset, int count)
    {
        try
        {
            return content.Read(buffer, offset, count);
        }
        catch (InvalidDataException)
        {
            // alphaTab and ScoreReader say what is wrong with a damaged entry.
            return 0;
        }
    }
}
