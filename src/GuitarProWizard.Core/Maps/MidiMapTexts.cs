using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Maps;

/// <summary>
/// The song map in a MIDI file: a marker for each section and a text for each scale and chord ("Scale: E Lydian", "Chord: Am7"), in the first track, which
/// has no notes. A repeat writes the entries of its bars again, and after a jump the entry that holds there is written once more, so the last one in the
/// file is always the one in force.
/// </summary>
internal static class MidiMapTexts
{
    public const string ScaleStart = "Scale: ";
    public const string ChordStart = "Chord: ";

    private const byte MetaEvent = 0xFF;
    private const byte TextType = 0x01;
    private const byte MarkerType = 0x06;
    private const byte EndOfTrackType = 0x2F;
    private const int ChunkHeaderLength = 8;
    private const int LengthOffset = 4;

    private sealed record Entry(MapPlace Place, string Text);

    private sealed record FileEvent(long Tick, byte[] Bytes);

    /// <summary>The MIDI file with the map of the song it was made from; the same bytes for a song without sections, scales and chords.</summary>
    public static byte[] Write(byte[] midi, Score score, IReadOnlyList<PlayedMasterBar> playedBars)
    {
        var map = SongMap.Read(score);
        List<FileEvent> events =
        [
            .. EventsOf([.. map.Sections.Select(section => new Entry(new MapPlace(section.Bar, 0), section.Name))], MarkerType, playedBars),
            .. EventsOf([.. map.Scales.Select(scale => new Entry(scale.Place, ScaleStart + MapScaleText.Format(scale.Choice)))], TextType, playedBars),
            .. EventsOf([.. map.Chords.Select(chord => new Entry(chord.Place, ChordStart + chord.Name))], TextType, playedBars),
        ];
        return events.Count == 0 ? midi : InFirstTrack(midi, events);
    }

    private static IEnumerable<FileEvent> EventsOf(List<Entry> entries, byte type, IReadOnlyList<PlayedMasterBar> playedBars)
    {
        int barBefore = -1;
        foreach (var played in playedBars)
        {
            int bar = (int)played.Bar.Index;
            var start = new MapPlace(bar, 0);
            bool isJump = bar != barBefore + 1;
            barBefore = bar;
            if (isJump && entries.LastOrDefault(entry => entry.Place <= start) is { } inForce && inForce.Place != start)
            {
                yield return EventOf(type, played.StartTick, inForce.Text);
            }

            foreach (var entry in entries.Where(entry => entry.Place.Bar == bar))
            {
                yield return EventOf(type, played.StartTick + entry.Place.Tick, entry.Text);
            }
        }
    }

    private static FileEvent EventOf(byte type, double tick, string text)
    {
        byte[] letters = MidiTrackNamer.NameBytes(text, OldTextCodePage.OfThisPc);
        using var bytes = new MemoryStream();
        bytes.WriteByte(MetaEvent);
        bytes.WriteByte(type);
        MidiTrackEndFixer.WriteVariableLength(bytes, letters.Length);
        bytes.Write(letters);
        return new FileEvent((long)Math.Round(tick), bytes.ToArray());
    }

    private static byte[] InFirstTrack(byte[] midi, List<FileEvent> added)
    {
        int header = ChunkHeaderLength + (int)MidiTrackEndFixer.ReadBigEndian(midi, LengthOffset);
        int contentStart = header + ChunkHeaderLength;
        int contentEnd = contentStart + (int)MidiTrackEndFixer.ReadBigEndian(midi, header + LengthOffset);
        if (EventsIn(midi[contentStart..contentEnd]) is not { } events)
        {
            return midi;
        }

        // The sort keeps the order of events at one tick: the title of the song stays first.
        var end = events[^1];
        var all = events.SkipLast(1).Concat(added).OrderBy(midiEvent => midiEvent.Tick).ToList();
        all.Add(end with { Tick = Math.Max(end.Tick, all[^1].Tick) });
        byte[] content = ContentOf(all);
        using var output = new MemoryStream();
        output.Write(midi, 0, header + LengthOffset);
        MidiTrackEndFixer.WriteBigEndian(output, content.Length);
        output.Write(content);
        output.Write(midi, contentEnd, midi.Length - contentEnd);
        return output.ToArray();
    }

    /// <summary>The events of a track that has only events of the song (tempo, time signature, names) and its end mark last; null for a track with notes.</summary>
    private static List<FileEvent>? EventsIn(byte[] content)
    {
        var events = new List<FileEvent>();
        int position = 0;
        long tick = 0;
        while (position < content.Length)
        {
            (long delta, int start) = MidiTrackEndFixer.ReadVariableLength(content, position);
            if (start + 1 >= content.Length || content[start] != MetaEvent)
            {
                return null;
            }

            tick += delta;
            (long length, int dataStart) = MidiTrackEndFixer.ReadVariableLength(content, start + 2);
            position = dataStart + (int)length;
            events.Add(new FileEvent(tick, content[start..position]));
        }

        return events.Count > 0 && events[^1].Bytes[1] == EndOfTrackType ? events : null;
    }

    private static byte[] ContentOf(List<FileEvent> events)
    {
        using var output = new MemoryStream();
        long tick = 0;
        foreach (var midiEvent in events)
        {
            MidiTrackEndFixer.WriteVariableLength(output, midiEvent.Tick - tick);
            output.Write(midiEvent.Bytes);
            tick = midiEvent.Tick;
        }

        return output.ToArray();
    }
}
