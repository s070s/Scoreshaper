using System.Buffers.Binary;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// Walks the bytes of a .gp3, .gp4 or .gp5 file. The files come from strangers, so every step is checked against what is left: a length or a
/// count that does not fit ends the walk with an <see cref="InvalidDataException"/>.
/// </summary>
internal sealed class OldGuitarProCursor(byte[] bytes)
{
    private int position;

    public static void Require(bool isAsExpected)
    {
        if (!isAsExpected)
        {
            throw new InvalidDataException("The bytes of the old Guitar Pro file do not match the song.");
        }
    }

    public void Skip(int count)
    {
        Require(count >= 0 && count <= bytes.Length - position);
        position += count;
    }

    public byte Byte()
    {
        Skip(1);
        return bytes[position - 1];
    }

    public int SignedByte() => (sbyte)Byte();

    public int Int16()
    {
        Skip(2);
        return BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(position - 2));
    }

    public int Int32()
    {
        Skip(4);
        return BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(position - 4));
    }

    public double Double()
    {
        Skip(8);
        return BinaryPrimitives.ReadDoubleLittleEndian(bytes.AsSpan(position - 8));
    }

    /// <summary>A count of things that follow, at most <paramref name="most"/>.</summary>
    public int Count(int most)
    {
        int count = Int32();
        Require(count >= 0 && count <= most);
        return count;
    }

    /// <summary>A text of a fixed room, with its length in a byte in front.</summary>
    public void SkipName(int room) => Skip(1 + room);

    /// <summary>A number with the size of what follows it: a byte with the length, then the letters.</summary>
    public void SkipSizedText() => Skip(Int32());

    /// <summary>The letters of a text whose size stands in front of it.</summary>
    public byte[] SizedText()
    {
        int length = Int32();
        Skip(length);
        return bytes[(position - length)..position];
    }

    /// <summary>A number that is not needed, a byte with the length, then the letters.</summary>
    public void SkipText()
    {
        Skip(4);
        Skip(Byte());
    }
}
