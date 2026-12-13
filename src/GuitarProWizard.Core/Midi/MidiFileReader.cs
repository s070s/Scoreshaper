using System.Globalization;
using GuitarProWizard.Core.Loading;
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
    internal static readonly ReadingSettings TolerantReading = new()
    {
        InvalidChannelEventParameterValuePolicy = InvalidChannelEventParameterValuePolicy.SnapToLimits,
        InvalidMetaEventParameterValuePolicy = InvalidMetaEventParameterValuePolicy.SnapToLimits,
        InvalidChunkSizePolicy = InvalidChunkSizePolicy.Ignore,
        NotEnoughBytesPolicy = NotEnoughBytesPolicy.Ignore,
        MissedEndOfTrackPolicy = MissedEndOfTrackPolicy.Ignore,
    };

    private enum CutShortOutcome { KeepWhatCouldBeRead = 1, FailTheSong = 2 }

    // What happens to a file that ends before its tracks do (a half download, a full disk): the song is made from what
    // could be read and the warning says what is missing, or the song fails and nothing is saved.
    // Owner question Q24: change this one value to switch.
    private static readonly CutShortOutcome OnCutShortFile = CutShortOutcome.KeepWhatCouldBeRead;

    private const int HeaderLength = 14;
    private const int ChunkHeaderLength = 8;
    private const int HeaderDataLength = 6;
    private const int LengthOffset = 4;
    private const int TrackCountOffset = 10;

    public static MidiSong Read(byte[] bytes) => Read(bytes, []);

    /// <param name="warnings">Gets a warning when the file ends early.</param>
    public static MidiSong Read(byte[] bytes, List<string> warnings)
    {
        bytes = WithoutRiffWrapper(bytes);
        var cutShort = FindCutShort(bytes);
        bool nothingToRead = cutShort?.BytesRead < HeaderLength;
        if (nothingToRead || (cutShort != null && OnCutShortFile == CutShortOutcome.FailTheSong))
        {
            throw new InvalidDataException(ReadFailures.CutShort);
        }

        MidiFile file;
        using (var stream = new MemoryStream(bytes))
        {
            file = MidiFile.Read(stream, TolerantReading);
        }

        var song = SongOf(file);
        if (cutShort != null)
        {
            bool hasNotes = song.Parts.Any(part => part.Notes.Count > 0);
            if (!hasNotes)
            {
                throw new InvalidDataException(ReadFailures.CutShort);
            }

            warnings.Add(cutShort.Value.Describe());
        }

        return song;
    }

    /// <summary>
    /// The song of a MIDI file that is already read (with <see cref="TolerantReading"/>), so a caller that needs the file for more than the song
    /// reads the bytes once.
    /// </summary>
    internal static MidiSong SongOf(MidiFile file)
    {
        var song = TimingOf(file);
        AddParts(song, file);
        return song;
    }

    /// <summary>
    /// The song of a MIDI file without its parts: the title, the tempos and the time signatures (what a <see cref="TempoClock"/> needs). Making the parts
    /// reads every note of the file again, which a caller that has the sound from the same file does not need.
    /// </summary>
    internal static MidiSong TimingOf(MidiFile file)
    {
        if (file.TimeDivision is not TicksPerQuarterNoteTimeDivision division)
        {
            throw new InvalidDataException(ReadFailures.UnsupportedMidi);
        }

        if (division.TicksPerQuarterNote <= 0)
        {
            throw new InvalidDataException("This MIDI file gives a beat no length (0 ticks), so its timing cannot be read.");
        }

        var song = new MidiSong { Title = FindTitle(file), TicksPerQuarter = division.TicksPerQuarterNote };
        var tempoMap = file.GetTempoMap();
        AddTimeSignatures(song, tempoMap);
        AddTempos(song, tempoMap);
        return song;
    }

    /// <summary>Reads the bytes with <see cref="TolerantReading"/> into the library's file.</summary>
    internal static MidiFile ReadFile(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return MidiFile.Read(stream, TolerantReading);
    }

    /// <summary>True when the file stops before the tracks it announces are complete.</summary>
    public static bool EndsEarly(byte[] bytes) => FindCutShort(WithoutRiffWrapper(bytes)) != null;

    /// <summary>
    /// A .rmi file is a Standard MIDI File inside a RIFF wrapper: the music starts after the 20-byte header and ends
    /// with the "data" chunk, which may be followed by other chunks (LIST/INFO).
    /// </summary>
    private static byte[] WithoutRiffWrapper(byte[] bytes)
    {
        if (!FileSignatures.IsRiffMidi(bytes))
        {
            return bytes;
        }

        const int DataLengthOffset = 16;
        int dataLength = BitConverter.ToInt32(bytes, DataLengthOffset);
        long end = Math.Min(bytes.Length, FileSignatures.RiffMidiHeaderLength + (long)Math.Max(0, dataLength));
        return bytes[FileSignatures.RiffMidiHeaderLength..(int)end];
    }

    /// <summary>How much of the file is there, and how much it should have (an estimate when whole tracks are missing).</summary>
    private readonly record struct CutShort(long BytesRead, long BytesExpected, int MissingTracks)
    {
        public string Describe()
        {
            string tracks = MissingTracks switch
            {
                0 => "",
                1 => " and 1 track",
                _ => $" and {MissingTracks} tracks",
            };
            return string.Create(CultureInfo.InvariantCulture,
                $"This MIDI file ends early ({BytesRead:N0} of about {BytesExpected:N0} bytes): the end of the song{tracks} may be missing.");
        }
    }

    /// <summary>
    /// Compares each chunk's stated length with the bytes really there, and the announced number of tracks with the
    /// tracks found. Null = the file is complete.
    /// </summary>
    private static CutShort? FindCutShort(byte[] bytes)
    {
        if (bytes.Length < HeaderLength)
        {
            return new CutShort(bytes.Length, HeaderLength, 0);
        }

        int announcedTracks = (bytes[TrackCountOffset] << 8) | bytes[TrackCountOffset + 1];
        long offset = ChunkHeaderLength + Math.Max(HeaderDataLength, ReadLength(bytes, LengthOffset));
        int tracksFound = 0;
        long trackBytes = 0;
        while (offset + ChunkHeaderLength <= bytes.Length)
        {
            long chunkBytes = ChunkHeaderLength + ReadLength(bytes, (int)offset + LengthOffset);
            bool isTrack = bytes.AsSpan((int)offset, LengthOffset).SequenceEqual("MTrk"u8);
            if (isTrack)
            {
                tracksFound++;
                trackBytes += chunkBytes;
            }

            bool overruns = offset + chunkBytes > bytes.Length;
            if (overruns && !isTrack && tracksFound >= announcedTracks)
            {
                // Something other than a track after the last track: trailing data, not a cut-off song.
                return null;
            }

            if (overruns && !EndsWithEndOfTrack(bytes))
            {
                // Cut inside this chunk: the tracks after it are missing too.
                int missingAfter = Math.Max(0, announcedTracks - tracksFound);
                return new CutShort(bytes.Length, offset + chunkBytes + missingAfter * AverageBytes(trackBytes, tracksFound), missingAfter);
            }

            offset += chunkBytes;
        }

        int missing = announcedTracks - tracksFound;
        return missing > 0 ? new CutShort(bytes.Length, offset + missing * AverageBytes(trackBytes, tracksFound), missing) : null;
    }

    /// <summary>A track that ends with its end-of-track mark (FF 2F 00) is complete, whatever its stated length says.</summary>
    private static bool EndsWithEndOfTrack(byte[] bytes) =>
        bytes.AsSpan(Math.Max(0, bytes.Length - 3)).SequenceEqual(new byte[] { 0xFF, 0x2F, 0x00 });

    private static long AverageBytes(long trackBytes, int tracks) => tracks == 0 ? 0 : trackBytes / tracks;

    private static long ReadLength(byte[] bytes, int offset) =>
        ((long)bytes[offset] << 24) | ((long)bytes[offset + 1] << 16) | ((long)bytes[offset + 2] << 8) | bytes[offset + 3];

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
            var notes = chunk.GetNotes().ToList();
            // The key depends on the channel only, and finding it walks the events of every track: once per channel, not once per note.
            var keyOfChannel = notes
                .Select(note => (int)note.Channel)
                .Distinct()
                .ToDictionary(channel => channel, channel => KeyFor(chunks, chunk, channel));
            var instruments = notes
                .GroupBy(note => keyOfChannel[note.Channel])
                .ToList();
            string chunkName = TrackName(chunk);
            foreach (var instrumentNotes in instruments)
            {
                int firstChannel = instrumentNotes.Min(note => note.Channel) + 1;
                var part = new MidiPart
                {
                    Name = PartName(chunkName, chunkIndex, instrumentNotes.Key, instruments.Count > 1, firstChannel, song.Parts),
                    Program = instrumentNotes.Key.Program,
                    IsDrums = instrumentNotes.Key.IsDrums,
                };
                part.Notes.AddRange(instrumentNotes.Select(note => new MidiNote(note.Time, note.Time + note.Length, note.NoteNumber, note.Velocity)));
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

    /// <summary>
    /// The track's own name; without one, the General MIDI instrument and the channel (e.g. "Electric Bass (finger),
    /// channel 3"), so parts of one file can be told apart. The family word (Guitars, Bass...) is not in the name: the
    /// rules find the family from the instrument sound.
    /// </summary>
    private static string PartName(
        string chunkName, int chunkIndex, InstrumentKey key, bool trackHasSeveralInstruments, int firstChannel, List<MidiPart> earlierParts)
    {
        string family = key.IsDrums ? "Drums" : InstrumentFamilies.OfProgram(key.Program).ToString();
        if (chunkName.Length > 0)
        {
            string channel = key.Channel == JoinedChannels ? "" : $", channel {key.Channel + 1}";
            return trackHasSeveralInstruments ? $"{chunkName} ({family}{channel})" : chunkName;
        }

        string instrument = key.IsDrums ? "Drums" : GeneralMidiInstruments[Math.Clamp(key.Program, 0, GeneralMidiInstruments.Count - 1)];
        string name = $"{instrument}, channel {firstChannel}";
        // The same instrument on the same channel in two tracks: the track number tells them apart.
        return earlierParts.Any(part => part.Name == name) ? $"{name} (track {chunkIndex + 1})" : name;
    }

    // The names must not move a track to another family: a "voice" in a name makes it Vocals, and without an instrument
    // word program 85 counts as a singer, but it is a synth sound; so General MIDI's "Lead 6 (voice)" is written
    // "Synth Lead 6 (vowel)".
    public static IReadOnlyList<string> GeneralMidiInstruments { get; } =
    [
        "Acoustic Grand Piano", "Bright Acoustic Piano", "Electric Grand Piano", "Honky-tonk Piano", "Electric Piano 1", "Electric Piano 2",
        "Harpsichord", "Clavinet", "Celesta", "Glockenspiel", "Music Box", "Vibraphone", "Marimba", "Xylophone", "Tubular Bells", "Dulcimer",
        "Drawbar Organ", "Percussive Organ", "Rock Organ", "Church Organ", "Reed Organ", "Accordion", "Harmonica", "Tango Accordion",
        "Acoustic Guitar (nylon)", "Acoustic Guitar (steel)", "Electric Guitar (jazz)", "Electric Guitar (clean)", "Electric Guitar (muted)",
        "Overdriven Guitar", "Distortion Guitar", "Guitar Harmonics",
        "Acoustic Bass", "Electric Bass (finger)", "Electric Bass (pick)", "Fretless Bass", "Slap Bass 1", "Slap Bass 2", "Synth Bass 1", "Synth Bass 2",
        "Violin", "Viola", "Cello", "Contrabass", "Tremolo Strings", "Pizzicato Strings", "Orchestral Harp", "Timpani",
        "String Ensemble 1", "String Ensemble 2", "Synth Strings 1", "Synth Strings 2", "Choir Aahs", "Voice Oohs", "Synth Voice", "Orchestra Hit",
        "Trumpet", "Trombone", "Tuba", "Muted Trumpet", "French Horn", "Brass Section", "Synth Brass 1", "Synth Brass 2",
        "Soprano Sax", "Alto Sax", "Tenor Sax", "Baritone Sax", "Oboe", "English Horn", "Bassoon", "Clarinet",
        "Piccolo", "Flute", "Recorder", "Pan Flute", "Blown Bottle", "Shakuhachi", "Whistle", "Ocarina",
        "Lead 1 (square)", "Lead 2 (sawtooth)", "Lead 3 (calliope)", "Lead 4 (chiff)", "Lead 5 (charang)", "Synth Lead 6 (vowel)", "Lead 7 (fifths)", "Lead 8 (bass + lead)",
        "Pad 1 (new age)", "Pad 2 (warm)", "Pad 3 (polysynth)", "Pad 4 (choir)", "Pad 5 (bowed)", "Pad 6 (metallic)", "Pad 7 (halo)", "Pad 8 (sweep)",
        "FX 1 (rain)", "FX 2 (soundtrack)", "FX 3 (crystal)", "FX 4 (atmosphere)", "FX 5 (brightness)", "FX 6 (goblins)", "FX 7 (echoes)", "FX 8 (sci-fi)",
        "Sitar", "Banjo", "Shamisen", "Koto", "Kalimba", "Bagpipe", "Fiddle", "Shanai",
        "Tinkle Bell", "Agogo", "Steel Drums", "Woodblock", "Taiko Drum", "Melodic Tom", "Synth Drum", "Reverse Cymbal",
        "Guitar Fret Noise", "Breath Noise", "Seashore", "Bird Tweet", "Telephone Ring", "Helicopter", "Applause", "Gunshot",
    ];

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
