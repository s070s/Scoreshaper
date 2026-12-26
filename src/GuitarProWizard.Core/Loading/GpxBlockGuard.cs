using System.Buffers.Binary;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// alphaTab follows the list of blocks of each file in a .gpx container with no memory of where it was, so a made-up list can send it round in a circle
/// without end. The blocks are walked once before, in alphaTab's steps, and such a file is refused.
/// </summary>
internal static class GpxBlockGuard
{
    /// <summary><paramref name="container"/> is the unpacked container with its mark; the blocks are counted from the byte after it.</summary>
    public static void Check(byte[] container)
    {
        var data = container.AsSpan(Math.Min(ScoreText.MarkLength, container.Length));
        var entries = new HashSet<long>();
        var listedBlocks = new HashSet<int>();
        for (long at = ScoreText.BlockLength; at >= 0 && at + sizeof(int) <= data.Length; at += ScoreText.BlockLength)
        {
            if (NumberAt(data, (int)at) != ScoreText.FileEntry)
            {
                continue;
            }

            if (!entries.Add(at))
            {
                throw new InvalidDataException(ReadFailures.Damaged);
            }

            at = EndOfList(data, (int)at, listedBlocks);
        }
    }

    /// <summary>Where alphaTab stands after the block list of the entry: at the last listed block, which may be behind the end of the file.</summary>
    private static long EndOfList(ReadOnlySpan<byte> data, int entry, HashSet<int> listedBlocks)
    {
        if (entry + ScoreText.BlockListOffset > data.Length)
        {
            return data.Length;
        }

        if (NumberAt(data, entry + ScoreText.SizeOffset) > data.Length)
        {
            throw new InvalidDataException(ReadFailures.Damaged);
        }

        long place = entry;
        for (int listed = entry + ScoreText.BlockListOffset; listed + sizeof(int) <= data.Length; listed += sizeof(int))
        {
            int block = NumberAt(data, listed);
            if (block == 0)
            {
                return place;
            }

            // Each block belongs to one file, once.
            if (!listedBlocks.Add(block))
            {
                throw new InvalidDataException(ReadFailures.Damaged);
            }

            place = (long)block * ScoreText.BlockLength;
        }

        return data.Length;
    }

    private static int NumberAt(ReadOnlySpan<byte> data, int at) => BinaryPrimitives.ReadInt32LittleEndian(data[at..]);
}
