using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>The beats and notes of an old Guitar Pro file, one after the other, as <see cref="OldGuitarProReader"/> asks for them.</summary>
internal sealed class OldGuitarProBeatReader(OldGuitarProCursor cursor, int version)
{
    private const int StringBits = 7;
    private const int MostCurvePoints = 240;

    /// <summary>The next beat of the file, tied to <paramref name="beat"/> and to the grace beats alphaTab made of its notes.</summary>
    public OldFileBeat Read(Beat beat, Queue<Beat> graceBeats, int stringCount)
    {
        int flags = cursor.Byte();
        cursor.Skip((flags & 0x40) != 0 ? 1 : 0); // empty or rest
        cursor.Skip(1); // length
        cursor.Skip((flags & 0x20) != 0 ? 4 : 0); // tuplet
        byte? chordBoxSwitch = (flags & 0x02) != 0 ? ReadChord() : null;
        if ((flags & 0x04) != 0)
        {
            cursor.SkipText();
        }

        var (vibratoBits, diveDepth, diveVibrato) = (flags & 0x08) != 0 ? ReadBeatEffects() : (0, null, 0);
        var (mix, tempoWords) = (flags & 0x10) != 0 ? ReadMix() : (null, []);
        var notes = ReadNotes(beat, graceBeats, stringCount);
        SkipBeatLayout();
        return new OldFileBeat(beat, notes)
        {
            Mix = mix,
            TempoWords = tempoWords,
            VibratoBits = vibratoBits,
            DiveDepth = diveDepth,
            DiveVibrato = diveVibrato,
            ChordBoxSwitch = chordBoxSwitch,
        };
    }

    private byte? ReadChord()
    {
        // Versions 3 and 4 say in a first byte whether the long form follows; version 5 has only the long form.
        if (version < 500 && cursor.Byte() == 0)
        {
            cursor.SkipSizedText();
            int stringFrets = version >= 406 ? 7 : 6;
            cursor.Skip(cursor.Int32() > 0 ? stringFrets * 4 : 0);
            return null;
        }

        if (version >= 400)
        {
            cursor.Skip(version >= 500 ? 17 : 16);
            cursor.SkipName(21);
            cursor.Skip(4 + 4 + (7 * 4) + 1 + 5 + 25);
        }
        else
        {
            cursor.Skip(25);
            cursor.SkipName(34);
            cursor.Skip(4 + (6 * 4) + 35);
        }

        return cursor.Byte();
    }

    private (int VibratoBits, int? DiveDepth, int DiveVibrato) ReadBeatEffects()
    {
        int first = cursor.Byte();
        int second = version >= 400 ? cursor.Byte() : 0;
        int? diveDepth = (first & 0x20) != 0 ? ReadTapOrDive() : null;
        // The whammy bar curve is laid out as a bend.
        int diveVibrato = (second & 0x04) != 0 ? ReadBend().Vibrato : 0;

        cursor.Skip((first & 0x40) != 0 ? 2 : 0); // strum
        cursor.Skip((second & 0x02) != 0 ? 1 : 0); // pick stroke
        return (version < 400 ? first & 0x03 : 0, diveDepth, diveVibrato);
    }

    /// <summary>Tapping, slapping or popping; in version 3 a zero is the whammy bar, and the number behind it its depth.</summary>
    private int? ReadTapOrDive()
    {
        int kind = cursor.SignedByte();
        if (version >= 400)
        {
            return null;
        }

        int depth = cursor.Int32();
        return kind == 0 ? depth : null;
    }

    private (OldFileMix? Mix, byte[] TempoWords) ReadMix()
    {
        cursor.Skip(1 + (version >= 500 ? 16 : 0)); // instrument
        int volume = cursor.SignedByte();
        int pan = cursor.SignedByte();
        int[] otherEffects = [cursor.SignedByte(), cursor.SignedByte(), cursor.SignedByte(), cursor.SignedByte()];
        // The sized text starts with a byte that holds the number of its letters.
        byte[] sizedWords = version >= 500 ? cursor.SizedText() : [];
        byte[] tempoWords = sizedWords.Length > 0 ? sizedWords[1..] : [];
        int tempo = cursor.Int32();
        // One length for each value that changes.
        int volumeLength = volume >= 0 ? cursor.Byte() : 0;
        int panLength = pan >= 0 ? cursor.Byte() : 0;
        cursor.Skip(otherEffects.Count(value => value >= 0));
        int tempoLength = tempo >= 0 ? cursor.Byte() : 0;
        bool isTempoHidden = tempo >= 0 && version >= 510 && cursor.Byte() != 0;
        int allTracks = version >= 400 ? cursor.Byte() : 0;
        cursor.Skip(version >= 500 ? 1 : 0); // wah pedal
        if (version >= 510)
        {
            cursor.SkipSizedText();
            cursor.SkipSizedText();
        }

        var mix = new OldFileMix(
            tempo >= 0 ? tempo : null, tempoLength, isTempoHidden, volume >= 0 ? volume : null, volumeLength, pan >= 0 ? pan : null, panLength, allTracks);
        return (mix, tempoWords);
    }

    private List<OldFileNote> ReadNotes(Beat beat, Queue<Beat> graceBeats, int stringCount)
    {
        int usedStrings = cursor.Byte();
        var notes = new List<OldFileNote>();
        for (int bit = StringBits - 1; bit >= 0; bit--)
        {
            // As alphaTab does, a bit for a string the track does not have is passed over.
            int fromTheTop = StringBits - 1 - bit;
            if ((usedStrings & (1 << bit)) == 0 || fromTheTop >= stringCount)
            {
                continue;
            }

            OldGuitarProCursor.Require(notes.Count < beat.Notes.Count);
            notes.Add(ReadNote(beat.Notes[notes.Count], stringCount - fromTheTop, graceBeats));
        }

        OldGuitarProCursor.Require(notes.Count == beat.Notes.Count);
        return notes;
    }

    private OldFileNote ReadNote(Note note, int stringLine, Queue<Beat> graceBeats)
    {
        int flags = cursor.Byte();
        bool hasKindAndFret = (flags & 0x20) != 0;
        int kind = hasKindAndFret ? cursor.Byte() : 0;
        (int Value, int Tuplet)? ownLength = (flags & 0x01) != 0 && version < 500 ? (cursor.SignedByte(), cursor.SignedByte()) : null;
        int? loudness = (flags & 0x10) != 0 ? cursor.SignedByte() : null;
        cursor.Skip(hasKindAndFret ? 1 : 0);
        cursor.Skip((flags & 0x80) != 0 ? 2 : 0); // fingers
        double? ownShare = null;
        if (version >= 500)
        {
            ownShare = (flags & 0x01) != 0 ? cursor.Double() : null;
            cursor.Skip(1);
        }

        var read = new OldFileNote(note, stringLine)
        {
            Kind = kind,
            Loudness = loudness,
            HasAccentBit = (flags & 0x40) != 0,
            OwnLength = ownLength,
            OwnShare = ownShare,
        };
        return (flags & 0x08) != 0 ? ReadNoteEffects(read, graceBeats) : read;
    }

    private OldFileNote ReadNoteEffects(OldFileNote note, Queue<Beat> graceBeats)
    {
        int first = cursor.Byte();
        int second = version >= 400 ? cursor.Byte() : 0;
        var (bendPoints, bendVibrato) = (first & 0x01) != 0 ? ReadBend() : ([], 0);
        var grace = (first & 0x10) != 0 ? ReadGrace(graceBeats) : null;
        cursor.Skip((second & 0x04) != 0 ? 1 : 0); // tremolo picking
        cursor.Skip((second & 0x08) != 0 ? 1 : 0); // slide
        var harmonic = (second & 0x10) != 0 ? ReadHarmonic() : null;
        cursor.Skip((second & 0x20) != 0 ? 2 : 0); // trill
        return note with { BendPoints = bendPoints, BendVibrato = bendVibrato, Grace = grace, Harmonic = harmonic };
    }

    private (List<(int Offset, int Value)> Points, int Vibrato) ReadBend()
    {
        cursor.Skip(5); // kind and height
        int count = cursor.Count(MostCurvePoints);
        var points = new List<(int Offset, int Value)>();
        int vibrato = 0;
        for (int point = 0; point < count; point++)
        {
            points.Add((cursor.Int32(), cursor.Int32()));
            vibrato = Math.Max(vibrato, cursor.Byte());
        }

        return (points, vibrato);
    }

    private OldFileGrace ReadGrace(Queue<Beat> graceBeats)
    {
        cursor.Skip(2); // fret and loudness
        int transition = cursor.SignedByte();
        cursor.Skip(version >= 500 ? 2 : 1); // length, and in version 5 dead or on the beat
        OldGuitarProCursor.Require(graceBeats.Count > 0 && graceBeats.Peek().Notes.Count == 1);
        return new OldFileGrace(graceBeats.Dequeue().Notes[0], transition);
    }

    private OldFileHarmonic? ReadHarmonic()
    {
        const int artificial = 2;
        const int tapped = 3;
        int kind = cursor.Byte();
        if (version >= 500 && kind == artificial)
        {
            return new OldFileHarmonic(cursor.Byte(), cursor.Byte(), cursor.Byte());
        }

        cursor.Skip(version >= 500 && kind == tapped ? 1 : 0);
        return null;
    }

    private void SkipBeatLayout()
    {
        if (version < 500)
        {
            return;
        }

        // Beams and octave signs; one of the bits brings a byte of its own.
        int layout = cursor.Int16();
        cursor.Skip((layout & 0x800) != 0 ? 1 : 0);
    }
}
