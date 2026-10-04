using GuitarProWizard.Core.Music;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Core.Midi;

/// <summary>Reads a Standard MIDI File with DryWetMIDI into a <see cref="MidiSong"/>.</summary>
public static class MidiFileReader
{
    // MIDI channel 10 (counted from 0) always plays drums in General MIDI.
    private const int DrumChannel = 9;
    private const int DefaultNumerator = 4;
    private const int DefaultDenominator = 4;
    private const double DefaultBeatsPerMinute = 120;

    // Many MIDI files in the wild break small rules (an instrument number above 127, a wrong chunk size). Reading them
    // anyway, with such values corrected, is more useful than refusing the whole song.
    private static readonly ReadingSettings TolerantReading = new()
    {
        InvalidChannelEventParameterValuePolicy = InvalidChannelEventParameterValuePolicy.SnapToLimits,
        InvalidMetaEventParameterValuePolicy = InvalidMetaEventParameterValuePolicy.SnapToLimits,
        InvalidChunkSizePolicy = InvalidChunkSizePolicy.Ignore,
        NotEnoughBytesPolicy = NotEnoughBytesPolicy.Ignore,
        MissedEndOfTrackPolicy = MissedEndOfTrackPolicy.Ignore,
    };

    public static MidiSong Read(byte[] bytes)
    {
        MidiFile file;
        using (var stream = new MemoryStream(bytes))
        {
            file = MidiFile.Read(stream, TolerantReading);
        }

        if (file.TimeDivision is not TicksPerQuarterNoteTimeDivision division)
        {
            throw new InvalidDataException("This MIDI file counts time in video frames (SMPTE), which is not supported.");
        }

        if (division.TicksPerQuarterNote <= 0)
        {
            throw new InvalidDataException("This MIDI file gives a beat no length (0 ticks), so its timing cannot be read.");
        }

        var song = new MidiSong { Title = FindTitle(file), TicksPerQuarter = division.TicksPerQuarterNote };
        var tempoMap = file.GetTempoMap();
        AddTimeSignatures(song, tempoMap);
        AddTempos(song, tempoMap);
        AddParts(song, file);
        return song;
    }

    private static void AddTimeSignatures(MidiSong song, TempoMap tempoMap)
    {
        song.TimeSignatures.Add(new MidiTimeSignature(0, DefaultNumerator, DefaultDenominator));
        foreach (var change in tempoMap.GetTimeSignatureChanges())
        {
            var signature = new MidiTimeSignature(change.Time, change.Value.Numerator, change.Value.Denominator);
            ReplaceOrAdd(song.TimeSignatures, signature, signature.Tick);
        }
    }

    private static void AddTempos(MidiSong song, TempoMap tempoMap)
    {
        song.Tempos.Add(new MidiTempo(0, DefaultBeatsPerMinute));
        foreach (var change in tempoMap.GetTempoChanges())
        {
            var tempo = new MidiTempo(change.Time, change.Value.BeatsPerMinute);
            ReplaceOrAdd(song.Tempos, tempo, tempo.Tick);
        }
    }

    /// <summary>A change at tick 0 replaces the default; later changes are added (the library returns them in order).</summary>
    private static void ReplaceOrAdd<T>(List<T> list, T item, long tick)
    {
        if (tick == 0)
        {
            list[0] = item;
            return;
        }

        list.Add(item);
    }

    /// <summary>
    /// One part per MIDI track and instrument. Channels of one track that set the same instrument are joined: some
    /// writers (alphaTab too) put bent notes of a guitar on a second channel, which is still the same guitar. Channels
    /// that never set an instrument stay apart, since nothing says they are the same instrument.
    /// </summary>
    private static void AddParts(MidiSong song, MidiFile file)
    {
        var chunks = file.GetTrackChunks().ToList();
        for (int chunkIndex = 0; chunkIndex < chunks.Count; chunkIndex++)
        {
            var chunk = chunks[chunkIndex];
            var instruments = chunk.GetNotes()
                .GroupBy(note => KeyFor(chunks, chunk, note.Channel))
                .ToList();
            string chunkName = TrackName(chunk);
            foreach (var instrumentNotes in instruments)
            {
                var part = new MidiPart
                {
                    Name = PartName(chunkName, chunkIndex, instrumentNotes.Key, instruments.Count > 1),
                    Program = instrumentNotes.Key.Program,
                    IsDrums = instrumentNotes.Key.IsDrums,
                };
                part.Notes.AddRange(instrumentNotes.Select(note => new MidiNote(note.Time, note.Time + note.Length, note.NoteNumber)));
                song.Parts.Add(part);
            }
        }
    }

    /// <summary>Channel = JoinedChannels when channels that set this instrument are one part.</summary>
    private readonly record struct InstrumentKey(bool IsDrums, int Program, int Channel);

    private const int JoinedChannels = -1;
    private const int DefaultProgram = 0;

    /// <summary>
    /// The channel's instrument: its first instrument change in its own track, else anywhere in the file. A channel
    /// that never sets one plays piano (0) and stays a part of its own.
    /// </summary>
    private static InstrumentKey KeyFor(List<TrackChunk> chunks, TrackChunk ownChunk, int channel)
    {
        int? program = FirstProgram(ownChunk, channel)
            ?? chunks.Select(chunk => FirstProgram(chunk, channel)).FirstOrDefault(found => found.HasValue);
        bool isDrums = channel == DrumChannel;
        bool joinable = isDrums || program.HasValue;
        return new InstrumentKey(isDrums, program ?? DefaultProgram, joinable ? JoinedChannels : channel);
    }

    /// <summary>The track's own name; without one, the instrument family and track number (e.g. "Guitars (track 2)").</summary>
    private static string PartName(string chunkName, int chunkIndex, InstrumentKey key, bool trackHasSeveralInstruments)
    {
        string family = key.IsDrums ? "Drums" : InstrumentFamilies.OfProgram(key.Program).ToString();
        string channel = key.Channel == JoinedChannels || !trackHasSeveralInstruments ? "" : $", channel {key.Channel + 1}";
        if (chunkName.Length == 0)
        {
            return $"{family} (track {chunkIndex + 1}{channel})";
        }

        return trackHasSeveralInstruments ? $"{chunkName} ({family}{channel})" : chunkName;
    }

    private static int? FirstProgram(TrackChunk chunk, int channel)
    {
        var change = chunk.Events.OfType<ProgramChangeEvent>().FirstOrDefault(programEvent => programEvent.Channel == channel);
        return change is null ? null : (int)change.ProgramNumber;
    }

    private static string TrackName(TrackChunk chunk) =>
        chunk.Events.OfType<SequenceTrackNameEvent>().FirstOrDefault()?.Text?.Trim() ?? "";

    /// <summary>MIDI files usually keep the song title as the name of the first track, which has no notes.</summary>
    private static string FindTitle(MidiFile file)
    {
        var first = file.GetTrackChunks().FirstOrDefault();
        if (first is null || first.GetNotes().Count > 0)
        {
            return "";
        }

        return TrackName(first);
    }
}
