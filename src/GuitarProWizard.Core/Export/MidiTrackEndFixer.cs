namespace GuitarProWizard.Core.Export;

/// <summary>
/// alphaTab ends each MIDI track at the end of its last bar, but still writes the note-offs of notes that ring on past
/// it (let ring, long notes) after that end marker. Strict players refuse such a file and lenient ones lose those
/// note-offs, so the notes would hang. The end marker is moved after the track's last event. A track with no end marker
/// at all (the tempo track ScoreShaper adds) gets one: Windows' own MIDI player refuses a file with such a track.
/// </summary>
public static class MidiTrackEndFixer
{
    private const int ChunkHeaderLength = 8;
    private const byte MetaEvent = 0xFF;
    private const byte EndOfTrack = 0x2F;
    private const byte SystemExclusive = 0xF0;
    private const byte SystemExclusiveContinued = 0xF7;
    private static readonly byte[] EndOfTrackEvent = [0x00, MetaEvent, EndOfTrack, 0x00];

    public static byte[] Fix(byte[] bytes)
    {
        using var output = new MemoryStream();
        int position = 0;
        while (position + ChunkHeaderLength <= bytes.Length)
        {
            int contentStart = position + ChunkHeaderLength;
            int contentEnd = (int)Math.Min(bytes.Length, contentStart + (long)ReadBigEndian(bytes, position + 4));
            byte[] content = bytes[contentStart..contentEnd];
            bool isTrack = bytes[position] == 'M' && bytes[position + 1] == 'T' && bytes[position + 2] == 'r' && bytes[position + 3] == 'k';
            byte[] fixedContent = isTrack ? MoveEndMarker(content) : content;
            output.Write(bytes, position, 4);
            WriteBigEndian(output, fixedContent.Length);
            output.Write(fixedContent);
            position = contentEnd;
        }

        return output.ToArray();
    }

    private static byte[] MoveEndMarker(byte[] content)
    {
        int position = 0;
        int status = 0;
        bool endsWithMarker = false;
        while (position < content.Length)
        {
            int eventStart = position;
            (long delta, position) = ReadVariableLength(content, position);
            if (position >= content.Length)
            {
                // A time with no event after it: the end marker goes in its place, at that time.
                return EndAt(content[..eventStart], delta);
            }

            byte first = content[position];
            endsWithMarker = false;
            if (first == MetaEvent && position + 1 < content.Length)
            {
                byte type = content[position + 1];
                (long length, int dataStart) = ReadVariableLength(content, position + 2);
                position = dataStart + (int)length;
                bool eventsFollow = type == EndOfTrack && position < content.Length;
                if (eventsFollow)
                {
                    return MoveToEnd(content, eventStart, delta, position);
                }

                endsWithMarker = type == EndOfTrack;
                continue;
            }

            if (first is SystemExclusive or SystemExclusiveContinued)
            {
                (long length, int dataStart) = ReadVariableLength(content, position + 1);
                position = dataStart + (int)length;
                continue;
            }

            // A status byte has its highest bit set; without one the previous status repeats ("running status").
            if ((first & 0x80) != 0)
            {
                status = first;
                position++;
            }

            int kind = status & 0xF0;
            position += kind is 0xC0 or 0xD0 ? 1 : 2;
        }

        return endsWithMarker ? content : EndAt(content, 0);
    }

    /// <summary>The events, then the end marker after the given time.</summary>
    private static byte[] EndAt(byte[] events, long delta)
    {
        using var output = new MemoryStream();
        output.Write(events);
        WriteVariableLength(output, delta);
        output.Write(EndOfTrackEvent, 1, EndOfTrackEvent.Length - 1);
        return output.ToArray();
    }

    /// <summary>Drops the early end marker (its time moves to the next event) and ends the track after its last event.</summary>
    private static byte[] MoveToEnd(byte[] content, int markerStart, long markerDelta, int afterMarker)
    {
        (long nextDelta, int nextEventBody) = ReadVariableLength(content, afterMarker);
        using var output = new MemoryStream();
        output.Write(content, 0, markerStart);
        WriteVariableLength(output, markerDelta + nextDelta);
        output.Write(content, nextEventBody, content.Length - nextEventBody);
        output.Write(EndOfTrackEvent);
        return output.ToArray();
    }

    internal static (long Value, int Next) ReadVariableLength(byte[] bytes, int position)
    {
        long value = 0;
        while (position < bytes.Length)
        {
            byte part = bytes[position++];
            value = (value << 7) | (uint)(part & 0x7F);
            if ((part & 0x80) == 0)
            {
                break;
            }
        }

        return (value, position);
    }

    internal static void WriteVariableLength(Stream output, long value)
    {
        var parts = new Stack<byte>();
        parts.Push((byte)(value & 0x7F));
        for (value >>= 7; value > 0; value >>= 7)
        {
            parts.Push((byte)((value & 0x7F) | 0x80));
        }

        foreach (byte part in parts)
        {
            output.WriteByte(part);
        }
    }

    internal static int ReadBigEndian(byte[] bytes, int position) =>
        (bytes[position] << 24) | (bytes[position + 1] << 16) | (bytes[position + 2] << 8) | bytes[position + 3];

    internal static void WriteBigEndian(Stream output, int value)
    {
        output.WriteByte((byte)(value >> 24));
        output.WriteByte((byte)(value >> 16));
        output.WriteByte((byte)(value >> 8));
        output.WriteByte((byte)value);
    }
}
