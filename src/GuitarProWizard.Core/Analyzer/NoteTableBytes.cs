using System.Buffers.Binary;
using System.Text;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Analyzer;

/// <summary>A note table as a small block of bytes: each column as the differences from row to row, in groups of seven bits, and a check number at the end.</summary>
internal static class NoteTableBytes
{
    /// <summary>Raised when the columns or their meaning change: an older block is then read from the song again.</summary>
    internal const byte Version = 1;

    private const int CheckBytes = sizeof(uint);

    public static byte[] Write(NoteTable table)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(Version);
            writer.Write7BitEncodedInt(table.RowCount);
            foreach (var property in Enum.GetValues<NoteProperty>())
            {
                WriteColumn(writer, table.Column(property));
            }

            writer.Write7BitEncodedInt(table.Song.Bars.Count);
            foreach (var bar in table.Song.Bars)
            {
                writer.Write7BitEncodedInt(bar.Bar);
                writer.Write7BitEncodedInt(bar.Ticks);
                writer.Write(bar.Seconds);
            }

            WriteNames(writer, table.Song.TrackNames);
            WriteNames(writer, table.Song.SectionNames);
        }

        byte[] bytes = new byte[stream.Length + CheckBytes];
        stream.Position = 0;
        stream.ReadExactly(bytes, 0, (int)stream.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(^CheckBytes), Crc32.Of(bytes.AsSpan(..^CheckBytes)));
        return bytes;
    }

    /// <summary>The table, or null when the bytes are of another version or were changed.</summary>
    public static NoteTable? Read(byte[] bytes)
    {
        bool isWhole = bytes.Length > CheckBytes && bytes[0] == Version
            && BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(^CheckBytes)) == Crc32.Of(bytes.AsSpan(..^CheckBytes));
        if (!isWhole)
        {
            return null;
        }

        using var reader = new BinaryReader(new MemoryStream(bytes, 1, bytes.Length - CheckBytes - 1), Encoding.UTF8);
        int rows = reader.Read7BitEncodedInt();
        int[][] columns = [.. Enum.GetValues<NoteProperty>().Select(_ => ReadColumn(reader, rows))];
        var bars = new TableBar[reader.Read7BitEncodedInt()];
        for (int index = 0; index < bars.Length; index++)
        {
            bars[index] = new TableBar(reader.Read7BitEncodedInt(), reader.Read7BitEncodedInt(), reader.ReadDouble());
        }

        return new NoteTable(columns, new NoteTableSong(bars, ReadNames(reader), ReadNames(reader)));
    }

    /// <summary>0 stands for no value; every other number is one more than the difference to the last value, folded so that small steps up and down both stay small.</summary>
    private static void WriteColumn(BinaryWriter writer, ReadOnlySpan<int> column)
    {
        long before = 0;
        foreach (int value in column)
        {
            if (value == NoteTable.None)
            {
                writer.Write7BitEncodedInt64(0);
                continue;
            }

            long step = value - before;
            writer.Write7BitEncodedInt64(((step << 1) ^ (step >> 63)) + 1);
            before = value;
        }
    }

    private static int[] ReadColumn(BinaryReader reader, int rows)
    {
        var column = new int[rows];
        long before = 0;
        for (int row = 0; row < rows; row++)
        {
            long folded = reader.Read7BitEncodedInt64() - 1;
            if (folded < 0)
            {
                column[row] = NoteTable.None;
                continue;
            }

            before += (folded >> 1) ^ -(folded & 1);
            column[row] = (int)before;
        }

        return column;
    }

    internal static void WriteNames(BinaryWriter writer, IReadOnlyList<string> names)
    {
        writer.Write7BitEncodedInt(names.Count);
        foreach (string name in names)
        {
            writer.Write(name);
        }
    }

    internal static string[] ReadNames(BinaryReader reader)
    {
        var names = new string[reader.Read7BitEncodedInt()];
        for (int index = 0; index < names.Length; index++)
        {
            names[index] = reader.ReadString();
        }

        return names;
    }
}
