using System.Text;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Export;

/// <summary>
/// alphaTab writes no track names, so a music program shows "Track 1", "Track 2" after a part is dragged or imported.
/// Each MIDI track gets the name of its score track (as Guitar Pro shows it), found by its place: the writer makes one MIDI
/// track per score track, in song order (tracks may share a channel, so the channel does not tell them apart).
/// </summary>
public static class MidiTrackNamer
{
    private const int ChunkHeaderLength = 8;
    private const byte MetaEvent = 0xFF;
    private const byte TrackNameType = 0x03;
    private const byte SystemExclusive = 0xF0;
    private const byte SystemExclusiveContinued = 0xF7;
    private const int NoChannel = -1;

    /// <summary>Long names are cut: a music program shows only their start anyway.</summary>
    private const int LongestName = 100;

    public static byte[] Name(byte[] bytes, IReadOnlyList<string> trackNames) => Name(bytes, trackNames, OldTextCodePage.OfThisPc);

    /// <param name="trackNames">The score tracks' names in song order, for the MIDI tracks that have channel events (a tempo track has none).</param>
    /// <param name="pcCodePage">The Windows code page of the PC, which the reader of the names goes by.</param>
    /// <param name="title">The song's title: the name of a first track that only holds the tempos; empty for none.</param>
    public static byte[] Name(byte[] bytes, IReadOnlyList<string> trackNames, int pcCodePage, string title = "")
    {
        int place = 0;
        bool isFirstTrack = true;
        using var output = new MemoryStream();
        int position = 0;
        while (position + ChunkHeaderLength <= bytes.Length)
        {
            int contentStart = position + ChunkHeaderLength;
            int contentEnd = (int)Math.Min(bytes.Length, contentStart + (long)MidiTrackEndFixer.ReadBigEndian(bytes, position + 4));
            byte[] content = bytes[contentStart..contentEnd];
            bool isTrack = bytes[position] == 'M' && bytes[position + 1] == 'T' && bytes[position + 2] == 'r' && bytes[position + 3] == 'k';
            byte[] namedContent = content;
            var (channel, hasName) = isTrack ? ReadStart(content) : (NoChannel, false);
            if (channel != NoChannel)
            {
                namedContent = hasName || place >= trackNames.Count ? content : WithName(content, trackNames[place], pcCodePage);
                place++;
            }
            else if (isTrack && isFirstTrack && !hasName)
            {
                namedContent = WithName(content, title, pcCodePage);
            }

            isFirstTrack &= !isTrack;
            output.Write(bytes, position, 4);
            MidiTrackEndFixer.WriteBigEndian(output, namedContent.Length);
            output.Write(namedContent);
            position = contentEnd;
        }

        return output.ToArray();
    }

    /// <summary>Latin-1, like the Windows music programs read it, when the app's own reader gives the name back; else UTF-8.</summary>
    internal static byte[] NameBytes(string name, int pcCodePage)
    {
        byte[] latin = Encoding.Latin1.GetBytes(name);
        return OldTextCodePage.Decode(latin, pcCodePage) == name ? latin : Encoding.UTF8.GetBytes(name);
    }

    private static byte[] WithName(byte[] content, string name, int pcCodePage)
    {
        // Cut by whole letters: a letter made of two characters is never split.
        string shortName = string.Concat(name.Trim().EnumerateRunes().Take(LongestName));
        if (shortName.Length == 0)
        {
            return content;
        }

        byte[] text = NameBytes(shortName, pcCodePage);
        using var output = new MemoryStream();
        output.WriteByte(0); // at the very start of the track
        output.WriteByte(MetaEvent);
        output.WriteByte(TrackNameType);
        MidiTrackEndFixer.WriteVariableLength(output, text.Length);
        output.Write(text);
        output.Write(content);
        return output.ToArray();
    }

    /// <summary>The channel of the track's first channel event, and whether a name comes before it.</summary>
    private static (int Channel, bool HasName) ReadStart(byte[] content)
    {
        int position = 0;
        bool hasName = false;
        while (position < content.Length)
        {
            (_, position) = MidiTrackEndFixer.ReadVariableLength(content, position);
            if (position >= content.Length)
            {
                break;
            }

            byte first = content[position];
            if (first == MetaEvent && position + 1 < content.Length)
            {
                hasName |= content[position + 1] == TrackNameType;
                (long length, int dataStart) = MidiTrackEndFixer.ReadVariableLength(content, position + 2);
                position = dataStart + (int)length;
                continue;
            }

            if (first is SystemExclusive or SystemExclusiveContinued)
            {
                (long length, int dataStart) = MidiTrackEndFixer.ReadVariableLength(content, position + 1);
                position = dataStart + (int)length;
                continue;
            }

            // The first channel event starts with its status byte (running status needs an earlier one).
            return (first & 0x80) != 0 ? (first & 0x0F, hasName) : (NoChannel, hasName);
        }

        return (NoChannel, hasName);
    }
}
