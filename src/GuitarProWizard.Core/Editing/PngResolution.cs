using System.Buffers.Binary;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Writes the dots per inch into a PNG picture (its pHYs block), so a layout or photo program opens an exported page at its paper size. The
/// picture encoder writes no such block itself.
/// </summary>
public static class PngResolution
{
    // The 8 bytes every PNG starts with and the header block of 25 bytes; the size block comes straight after them.
    private const int AfterHeader = 33;
    private const int LengthBytes = 4;
    private const int DataBytes = 9;
    private const byte PerMetre = 1;
    private const double MetresPerInch = 0.0254;
    private const uint CrcPolynomial = 0xEDB88320;
    private const int BitsPerByte = 8;

    /// <summary>The picture with its dots per inch in it; the dots themselves are unchanged.</summary>
    public static byte[] Mark(byte[] png, int dotsPerInch) => [.. png.AsSpan(0, AfterHeader), .. SizeBlock(dotsPerInch), .. png.AsSpan(AfterHeader)];

    private static byte[] SizeBlock(int dotsPerInch)
    {
        // Length, the name, across, down, the unit, and the check number over everything but the length.
        byte[] block = new byte[LengthBytes + LengthBytes + DataBytes + LengthBytes];
        int dotsPerMetre = (int)Math.Round(dotsPerInch / MetresPerInch);
        BinaryPrimitives.WriteInt32BigEndian(block, DataBytes);
        "pHYs"u8.CopyTo(block.AsSpan(4));
        BinaryPrimitives.WriteInt32BigEndian(block.AsSpan(8), dotsPerMetre);
        BinaryPrimitives.WriteInt32BigEndian(block.AsSpan(12), dotsPerMetre);
        block[16] = PerMetre;
        BinaryPrimitives.WriteUInt32BigEndian(block.AsSpan(17), Crc(block.AsSpan(4, LengthBytes + DataBytes)));
        return block;
    }

    private static uint Crc(ReadOnlySpan<byte> bytes)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in bytes)
        {
            crc ^= value;
            for (int bit = 0; bit < BitsPerByte; bit++)
            {
                crc = (crc & 1) == 0 ? crc >> 1 : (crc >> 1) ^ CrcPolynomial;
            }
        }

        return ~crc;
    }
}
