namespace GuitarProWizard.Core.Loading;

/// <summary>The check number CRC-32 that zip and PNG files store.</summary>
public static class Crc32
{
    private const uint Polynomial = 0xEDB88320;
    private const int BitsPerByte = 8;

    private static readonly uint[] Table = [.. Enumerable.Range(0, byte.MaxValue + 1).Select(value => AfterBits((uint)value))];

    public static uint Of(ReadOnlySpan<byte> bytes) => Of(0, bytes);

    /// <summary>The number over more bytes, when <paramref name="before"/> is the number over those in front of them.</summary>
    public static uint Of(uint before, ReadOnlySpan<byte> bytes)
    {
        uint crc = ~before;
        foreach (byte value in bytes)
        {
            crc = (crc >> BitsPerByte) ^ Table[(byte)(crc ^ value)];
        }

        return ~crc;
    }

    private static uint AfterBits(uint crc)
    {
        for (int bit = 0; bit < BitsPerByte; bit++)
        {
            crc = (crc & 1) == 0 ? crc >> 1 : (crc >> 1) ^ Polynomial;
        }

        return crc;
    }
}
