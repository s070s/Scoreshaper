using System.Text;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A change of the mix table on a beat. -1 leaves a value as it is.</summary>
internal sealed record TestMix(int Tempo = -1, int Volume = -1, int Pan = -1, byte TempoLength = 0, byte VolumeLength = 0, byte PanLength = 0,
    byte AllTracks = 0, bool IsTempoHidden = false, sbyte Instrument = -1)
{
    /// <summary>Version 5: the word of the tempo change.</summary>
    public string Words { get; init; } = "";
}

/// <summary>A grace note before a note: its fret and how it goes over into the note (2 is a bend).</summary>
internal sealed record TestGrace(byte Fret, byte Transition)
{
    /// <summary>Version 5 only: the grace note is played on the beat, not before it.</summary>
    public bool IsOnBeat { get; init; }
}

/// <summary>One note. <see cref="Line"/> counts from the lowest of the six strings, which is 1. <see cref="Harmonic"/> is the kind and the bytes after it.</summary>
internal sealed record TestNote(int Line, byte Fret)
{
    public byte? Loudness { get; init; }
    public bool HasAccent { get; init; }

    /// <summary>Versions 3 and 4: the note's own sounding length, as the note value and tuplet bytes.</summary>
    public (sbyte Length, sbyte Tuplet)? OwnLength { get; init; }

    /// <summary>Version 5: the note's own sounding length as a share of the written one.</summary>
    public double? Share { get; init; }

    public bool IsPalmMuted { get; init; }
    public bool IsGhost { get; init; }

    /// <summary>The fingers of the two hands, as versions 4 and 5 store them: -1 for a hand without one.</summary>
    public (sbyte Left, sbyte Right)? Fingers { get; init; }

    /// <summary>The note hammers on to the next one on its string.</summary>
    public bool IsHammerOn { get; init; }
    public TestGrace? Grace { get; init; }
    public byte[]? Harmonic { get; init; }
    public (int Offset, int Value)[] Bend { get; init; } = [];

    /// <summary>The vibrato value of the last point of the bend, 0 to 3.</summary>
    public byte BendVibrato { get; init; }

    /// <summary>The vibrato mark of the note, which versions 4 and 5 have.</summary>
    public bool HasVibrato { get; init; }

    /// <summary>Tremolo picking, slide and trill: marks whose bytes only have to be passed over.</summary>
    public bool HasOtherEffects { get; init; }

    /// <summary>1 is a normal note, 2 is tied to the note before, 3 is muted (an x).</summary>
    public byte Kind { get; init; } = 1;

    /// <summary>The note has effects only, without a kind and a fret, as a string that only carries a grace note is stored.</summary>
    public bool HasNoKindAndFret { get; init; }
}

/// <summary>One beat; without notes it is a rest.</summary>
internal sealed record TestBeat
{
    /// <summary>0 is a quarter, 1 an eighth.</summary>
    public sbyte Duration { get; init; }

    /// <summary>How many notes share the time (3 for a triplet); 0 for none.</summary>
    public int Tuplet { get; init; }

    public bool IsDotted { get; init; }

    public TestMix? Mix { get; init; }
    public TestNote[] Notes { get; init; } = [];
    public string? Text { get; init; }

    /// <summary>The beat without notes is no rest: a voice of such beats is unused.</summary>
    public bool IsUnused { get; init; }

    /// <summary>A chord box, and its switch.</summary>
    public byte? ChordShown { get; init; }

    /// <summary>The chord of <see cref="ChordShown"/> has no finger positions.</summary>
    public bool HasNoChordFrets { get; init; }

    /// <summary>Bits 1 and 2 of the beat effects.</summary>
    public byte VibratoBits { get; init; }

    /// <summary>A whammy bar dive of version 3, or (with any number) a whammy bar curve of the later versions.</summary>
    public int? Dive { get; init; }

    /// <summary>Versions 4 and 5: the points of the curve of <see cref="Dive"/>: places from 0 to 60 and heights of 100 for a whole tone.</summary>
    public (int Offset, int Value)[] DivePoints { get; init; } = [];

    /// <summary>The vibrato value of the last point of the whammy bar curve, 0 to 3.</summary>
    public byte DiveVibrato { get; init; }

    /// <summary>Version 5: the second byte pair of beat marks; 2 is a stem set down, 8 a stem set up.</summary>
    public short SecondFlags { get; init; }

    /// <summary>Version 3: 1 tapping, 2 slapping, 3 popping; 0 for none.</summary>
    public byte TapKind { get; init; }

    public static TestBeat Tempo(int tempo) => new() { Mix = new TestMix(Tempo: tempo) };
}

/// <summary>A track; the flags are 0x01 drums, 0x10 solo and 0x20 mute.</summary>
internal sealed record TestTrack(string Name = "Guitar", byte Flags = 0)
{
    /// <summary>The MIDI channel, 1 to 16; null gives each track the channel of its place.</summary>
    public int? Channel { get; init; }

    /// <summary>The number of strings the file gives; the seventh has the tuning 0.</summary>
    public int Strings { get; init; } = 6;

    /// <summary>The MIDI sound of the track's channel; 25 is a steel guitar.</summary>
    public int Instrument { get; init; } = 25;

    /// <summary>The seven tunings, the highest string first; null is standard tuning.</summary>
    public int[]? Tuning { get; init; }
}

/// <summary>The signs of one bar. <see cref="Ending"/> is the highest number of an ending of versions 3 and 4; 0 for none.</summary>
internal sealed record TestBarSigns(bool IsRepeatStart = false, bool IsRepeatEnd = false, byte Ending = 0, sbyte? Key = null)
{
    public bool IsDoubleBar { get; init; }

    /// <summary>A new time signature of the bar.</summary>
    public (byte Count, byte Unit)? Time { get; init; }

    /// <summary>Version 5: the four beam groups, in eighths, of a new time signature.</summary>
    public byte[]? Beams { get; init; }
}

/// <summary>Writes small Guitar Pro 3, 4, 5.00 and 5.10 songs, byte by byte.</summary>
internal sealed class OldSongBuilder
{
    private const int ChannelCount = 64;
    private const int DirectionCount = 19;
    private static readonly int[] Tuning = [64, 59, 55, 50, 45, 40, 0];

    public int Version { get; init; } = 500;
    public int Tempo { get; init; } = 120;
    public string TempoWords { get; init; } = "";
    public bool IsStartTempoHidden { get; init; }
    public int Key { get; init; }

    /// <summary>The number of the track the words belong to, counted from 1; 0 for none. Versions 4 and 5 have words.</summary>
    public int LyricsTrack { get; init; }

    /// <summary>The five texts of the words with the bar each starts in, written with the Windows code page 1252 when not UTF-8.</summary>
    public (int FirstBar, byte[] Text)[] Lyrics { get; init; } = [];

    /// <summary>One line of the song's notice.</summary>
    public string NoticeLine { get; init; } = "";

    public TestTrack[] Tracks { get; init; } = [new TestTrack()];

    /// <summary>The signs of the bars that have some, by the number of the bar from 0.</summary>
    public Dictionary<int, TestBarSigns> Signs { get; init; } = [];

    /// <summary>The beats of the second voice of every bar of every track; version 5 has one.</summary>
    public TestBeat[] SecondVoice { get; init; } = [];

    /// <summary>The bytes of a song: for each bar, for each track, the beats of its first voice.</summary>
    public byte[] Build(params TestBeat[][][] bars)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        WriteHead(writer);
        writer.Write(bars.Length);
        writer.Write(Tracks.Length);
        for (int bar = 0; bar < bars.Length; bar++)
        {
            WriteMasterBar(writer, isFirst: bar == 0, Signs.GetValueOrDefault(bar) ?? new TestBarSigns());
        }

        for (int track = 0; track < Tracks.Length; track++)
        {
            WriteTrack(writer, Tracks[track], Tracks[track].Channel ?? track + 1);
        }

        foreach (var bar in bars)
        {
            foreach (var beats in bar)
            {
                WriteBar(writer, beats);
            }
        }

        writer.Flush();
        return stream.ToArray();
    }

    private void WriteHead(BinaryWriter writer)
    {
        WriteName(writer, $"FICHIER GUITAR PRO v{Version / 100}.{Version % 100:00}", 30);
        int textCount = Version >= 500 ? 9 : 8;
        for (int text = 0; text < textCount; text++)
        {
            WriteText(writer, "");
        }

        writer.Write(NoticeLine.Length > 0 ? 1 : 0);
        if (NoticeLine.Length > 0)
        {
            WriteText(writer, NoticeLine);
        }

        if (Version < 500)
        {
            writer.Write((byte)0); // no triplet feel
        }

        if (Version >= 400)
        {
            WriteLyrics(writer);
        }

        if (Version >= 510)
        {
            writer.Write(new byte[19]);
        }

        if (Version >= 500)
        {
            WritePageSetup(writer);
            WriteText(writer, TempoWords);
        }

        writer.Write(Tempo);
        if (Version >= 510)
        {
            writer.Write(IsStartTempoHidden);
        }

        writer.Write(Key);
        if (Version >= 400)
        {
            writer.Write((byte)0); // octave
        }

        for (int channel = 0; channel < ChannelCount; channel++)
        {
            writer.Write(InstrumentOfChannel(channel + 1));
            writer.Write(new byte[] { 104, 64, 0, 0, 0, 0, 0, 0 });
        }

        if (Version < 500)
        {
            return;
        }

        for (int direction = 0; direction < DirectionCount; direction++)
        {
            writer.Write((short)-1);
        }

        writer.Write(0); // unused
    }

    private void WriteLyrics(BinaryWriter writer)
    {
        writer.Write(LyricsTrack);
        for (int line = 0; line < 5; line++)
        {
            var (firstBar, text) = line < Lyrics.Length ? Lyrics[line] : (1, []);
            writer.Write(firstBar);
            writer.Write(text.Length);
            writer.Write(text);
        }
    }

    private static void WritePageSetup(BinaryWriter writer)
    {
        writer.Write(new byte[28]);
        writer.Write((short)0);
        for (int text = 0; text < 10; text++)
        {
            WriteText(writer, "");
        }
    }

    private void WriteMasterBar(BinaryWriter writer, bool isFirst, TestBarSigns signs)
    {
        bool hasTime = isFirst || signs.Time is not null;
        int flags = (hasTime ? 0x03 : 0) | (signs.IsDoubleBar ? 0x80 : 0) | (signs.IsRepeatStart ? 0x04 : 0) | (signs.IsRepeatEnd ? 0x08 : 0)
            | (signs.Ending != 0 ? 0x10 : 0) | (signs.Key is not null ? 0x40 : 0);
        writer.Write((byte)flags);
        var (count, unit) = signs.Time ?? (4, 4);
        writer.Write(hasTime ? new[] { count, unit } : []);
        if (signs.IsRepeatEnd)
        {
            writer.Write((byte)1); // one repeat
        }

        if (signs.Ending != 0)
        {
            writer.Write(signs.Ending);
        }

        if (signs.Key is { } key)
        {
            writer.Write(key);
            writer.Write((byte)0); // major
        }

        if (Version < 500)
        {
            return;
        }

        if (hasTime)
        {
            writer.Write(signs.Beams ?? new byte[4]); // beams of the new time signature
        }

        writer.Write(new byte[3]); // no endings, no triplet feel, a blank
    }

    private int InstrumentOfChannel(int channel) =>
        Tracks.Where((track, index) => (track.Channel ?? index + 1) == channel).Select(track => track.Instrument).FirstOrDefault(25);

    private void WriteTrack(BinaryWriter writer, TestTrack track, int channel)
    {
        writer.Write(track.Flags);
        WriteName(writer, track.Name, 40);
        writer.Write(track.Strings);
        foreach (int pitch in track.Tuning ?? Tuning)
        {
            writer.Write(pitch);
        }

        writer.Write(1); // port
        writer.Write(channel);
        writer.Write(channel);
        writer.Write(24); // frets
        writer.Write(0); // capo
        writer.Write(0); // colour
        if (Version < 500)
        {
            return;
        }

        writer.Write((byte)0x03); // tab and notes
        writer.Write(new byte[44]);
        if (Version >= 510)
        {
            writer.Write(new byte[4]);
            WriteText(writer, "");
            WriteText(writer, "");
        }
    }

    private void WriteBar(BinaryWriter writer, TestBeat[] beats)
    {
        if (Version >= 500)
        {
            writer.Write((byte)0);
        }

        writer.Write(beats.Length);
        foreach (var beat in beats)
        {
            WriteBeat(writer, beat);
        }

        if (Version < 500)
        {
            return;
        }

        writer.Write(SecondVoice.Length);
        foreach (var beat in SecondVoice)
        {
            WriteBeat(writer, beat);
        }
    }

    private void WriteBeat(BinaryWriter writer, TestBeat beat)
    {
        bool isRest = beat.Notes.Length == 0;
        bool hasEffects = beat.VibratoBits != 0 || beat.Dive is not null || beat.TapKind != 0;
        int flags = (beat.Tuplet != 0 ? 0x20 : 0) | (isRest ? 0x40 : 0) | (beat.ChordShown is not null ? 0x02 : 0) | (beat.Text is not null ? 0x04 : 0)
            | (hasEffects ? 0x08 : 0) | (beat.Mix is not null ? 0x10 : 0) | (beat.IsDotted ? 0x01 : 0);
        writer.Write((byte)flags);
        if (isRest)
        {
            writer.Write((byte)(beat.IsUnused ? 0x00 : 0x02)); // empty, or a rest
        }

        writer.Write(beat.Duration);
        if (beat.Tuplet != 0)
        {
            writer.Write(beat.Tuplet);
        }

        if (beat.ChordShown is { } shown)
        {
            WriteChord(writer, shown, beat.HasNoChordFrets);
        }

        if (beat.Text is not null)
        {
            WriteText(writer, beat.Text);
        }

        if (hasEffects)
        {
            WriteBeatEffects(writer, beat);
        }

        if (beat.Mix is not null)
        {
            WriteMix(writer, beat.Mix);
        }

        var notes = beat.Notes.OrderByDescending(note => note.Line).ToList();
        writer.Write((byte)notes.Sum(note => 1 << note.Line));
        notes.ForEach(note => WriteNote(writer, note));
        if (Version >= 500)
        {
            writer.Write(beat.SecondFlags);
        }
    }

    private void WriteChord(BinaryWriter writer, byte shown, bool hasNoFrets)
    {
        if (Version < 500)
        {
            writer.Write((byte)1); // the long form
        }

        int before = Version >= 500 ? 17 : Version >= 400 ? 16 : 25;
        writer.Write(new byte[before]);
        WriteName(writer, "Em", Version >= 400 ? 21 : 34);
        if (Version < 400)
        {
            writer.Write(new byte[4]);
            writer.Write(ChordFrets(6, hasNoFrets));
            writer.Write(new byte[35]);
            writer.Write(shown);
            return;
        }

        writer.Write(new byte[4 + 4]);
        writer.Write(ChordFrets(7, hasNoFrets));
        writer.Write(new byte[1 + 5 + 25]);
        writer.Write(shown);
    }

    /// <summary>The fret of each string, four bytes each: all open, or all -1 for a chord that names no positions.</summary>
    private static byte[] ChordFrets(int strings, bool hasNoFrets) => [.. Enumerable.Repeat((byte)(hasNoFrets ? 255 : 0), strings * 4)];

    private void WriteBeatEffects(BinaryWriter writer, TestBeat beat)
    {
        bool isDive = beat.Dive is not null;
        bool hasTapOrDive = (isDive || beat.TapKind != 0) && Version < 400;
        writer.Write((byte)(beat.VibratoBits | (hasTapOrDive ? 0x20 : 0)));
        if (Version >= 400)
        {
            writer.Write((byte)(isDive ? 0x04 : 0));
        }

        if (beat.TapKind != 0 && Version < 400)
        {
            writer.Write(beat.TapKind);
            writer.Write(0);
            return;
        }

        if (!isDive)
        {
            return;
        }

        if (Version < 400)
        {
            writer.Write((byte)0); // the whammy bar
            writer.Write(beat.Dive!.Value);
            return;
        }

        writer.Write((byte)1); // kind of curve
        writer.Write(beat.Dive!.Value);
        writer.Write(beat.DivePoints.Length);
        WritePoints(writer, beat.DivePoints, beat.DiveVibrato);
    }

    private void WriteMix(BinaryWriter writer, TestMix mix)
    {
        writer.Write(mix.Instrument);
        if (Version >= 500)
        {
            writer.Write(new byte[16]);
        }

        writer.Write((sbyte)mix.Volume);
        writer.Write((sbyte)mix.Pan);
        writer.Write(new byte[] { 255, 255, 255, 255 }); // chorus, reverb, phaser and tremolo stay
        if (Version >= 500)
        {
            WriteText(writer, mix.Words);
        }

        writer.Write(mix.Tempo);
        WriteMixLengths(writer, mix);
        if (Version >= 400)
        {
            writer.Write(mix.AllTracks);
        }

        if (Version >= 500)
        {
            writer.Write((sbyte)-1); // no wah pedal
        }

        if (Version >= 510)
        {
            WriteText(writer, "");
            WriteText(writer, "");
        }
    }

    private void WriteMixLengths(BinaryWriter writer, TestMix mix)
    {
        if (mix.Volume >= 0)
        {
            writer.Write(mix.VolumeLength);
        }

        if (mix.Pan >= 0)
        {
            writer.Write(mix.PanLength);
        }

        if (mix.Tempo < 0)
        {
            return;
        }

        writer.Write(mix.TempoLength);
        if (Version >= 510)
        {
            writer.Write(mix.IsTempoHidden);
        }
    }

    private void WriteNote(BinaryWriter writer, TestNote note)
    {
        bool hasEffects = note.Grace is not null || note.Harmonic is not null || note.Bend.Length > 0 || note.HasOtherEffects || note.HasVibrato || note.IsHammerOn
            || note.IsPalmMuted;
        bool hasOwnLength = Version < 500 ? note.OwnLength is not null : note.Share is not null;
        bool hasKindAndFret = !note.HasNoKindAndFret;
        int flags = (hasKindAndFret ? 0x20 : 0) | (note.HasAccent ? 0x40 : 0) | (note.IsGhost ? 0x04 : 0) | (note.Loudness is not null ? 0x10 : 0) | (hasEffects ? 0x08 : 0)
            | (note.Fingers is not null ? 0x80 : 0) | (hasOwnLength ? 0x01 : 0);
        writer.Write((byte)flags);
        if (hasKindAndFret)
        {
            writer.Write(note.Kind);
        }

        if (Version < 500 && note.OwnLength is { } own)
        {
            writer.Write(own.Length);
            writer.Write(own.Tuplet);
        }

        if (note.Loudness is { } loudness)
        {
            writer.Write(loudness);
        }

        if (hasKindAndFret)
        {
            writer.Write(note.Fret);
        }

        if (note.Fingers is { } fingers)
        {
            writer.Write(fingers.Left);
            writer.Write(fingers.Right);
        }

        if (Version >= 500)
        {
            writer.Write(note.Share is { } share ? BitConverter.GetBytes(share) : []);
            writer.Write((byte)0);
        }

        if (hasEffects)
        {
            WriteNoteEffects(writer, note);
        }
    }

    private void WriteNoteEffects(BinaryWriter writer, TestNote note)
    {
        writer.Write((byte)((note.Bend.Length > 0 ? 0x01 : 0) | (note.Grace is not null ? 0x10 : 0) | (note.IsHammerOn ? 0x02 : 0)));
        if (Version >= 400)
        {
            writer.Write((byte)((note.HasOtherEffects ? 0x2C : 0) | (note.Harmonic is not null ? 0x10 : 0) | (note.HasVibrato ? 0x40 : 0) | (note.IsPalmMuted ? 0x02 : 0)));
        }

        if (note.Bend.Length > 0)
        {
            WriteBend(writer, note.Bend, note.BendVibrato);
        }

        if (note.Grace is { } grace)
        {
            writer.Write(new byte[] { grace.Fret, 6, grace.Transition, 1 });
            writer.Write(Version >= 500 ? new byte[] { (byte)(grace.IsOnBeat ? 2 : 0) } : []);
        }

        // Version 3 has none of the marks below.
        if (Version < 400)
        {
            return;
        }

        if (note.HasOtherEffects)
        {
            writer.Write(new byte[] { 1, 1 }); // tremolo picking, slide
        }

        writer.Write(note.Harmonic ?? []);
        if (note.HasOtherEffects)
        {
            writer.Write(new byte[] { 2, 1 }); // trill
        }
    }

    private static void WriteBend(BinaryWriter writer, (int Offset, int Value)[] points, byte vibrato)
    {
        writer.Write((byte)1); // kind of bend
        writer.Write(100);
        writer.Write(points.Length);
        WritePoints(writer, points, vibrato);
    }

    // Only the last point has the vibrato.
    private static void WritePoints(BinaryWriter writer, (int Offset, int Value)[] points, byte vibrato)
    {
        for (int point = 0; point < points.Length; point++)
        {
            writer.Write(points[point].Offset);
            writer.Write(points[point].Value);
            writer.Write(point == points.Length - 1 ? vibrato : (byte)0);
        }
    }

    /// <summary>A length byte, then the letters filled up to a fixed number of bytes.</summary>
    private static void WriteName(BinaryWriter writer, string text, int space)
    {
        byte[] letters = Encoding.ASCII.GetBytes(text);
        writer.Write((byte)letters.Length);
        writer.Write(letters);
        writer.Write(new byte[space - letters.Length]);
    }

    private static void WriteText(BinaryWriter writer, string text)
    {
        byte[] letters = Encoding.ASCII.GetBytes(text);
        writer.Write(letters.Length + 1);
        writer.Write((byte)letters.Length);
        writer.Write(letters);
    }
}
