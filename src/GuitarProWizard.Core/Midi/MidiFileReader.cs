using System.Buffers.Binary;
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

    // A guitar with one MIDI channel for each string has four to eight of them.
    private const int FewestStringChannels = 4;
    private const int MostStringChannels = 8;

    // Many MIDI files in the wild break small rules (an instrument number above 127, a wrong chunk size). Reading them
    // anyway, with such values corrected, is more useful than refusing the whole song.
    internal static ReadingSettings TolerantReading => TolerantReadingFor(OldTextCodePage.OfThisPc);

    private static ReadingSettings TolerantReadingFor(int pcCodePage) => new()
    {
        InvalidChannelEventParameterValuePolicy = InvalidChannelEventParameterValuePolicy.SnapToLimits,
        InvalidMetaEventParameterValuePolicy = InvalidMetaEventParameterValuePolicy.SnapToLimits,
        InvalidChunkSizePolicy = InvalidChunkSizePolicy.Ignore,
        NotEnoughBytesPolicy = NotEnoughBytesPolicy.Ignore,
        MissedEndOfTrackPolicy = MissedEndOfTrackPolicy.Ignore,
        // MIDI does not say which alphabet its texts use; without this the library reads English letters only.
        DecodeTextCallback = (bytes, _) => OldTextCodePage.Decode(bytes, pcCodePage),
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
    private const int EndOfTrackLength = 3;

    // A karaoke file marks its title so, and names its first track so, which is the title of no song.
    private const string KaraokeTitleMark = "@T";
    private const string KaraokeTrackName = "Soft karaoke";

    public static MidiSong Read(byte[] bytes) => Read(bytes, []);

    public static MidiSong Read(byte[] bytes, List<string> warnings) => Read(bytes, warnings, OldTextCodePage.OfThisPc);

    /// <param name="warnings">Gets a warning when the file ends early, and one that names what the song does not take over.</param>
    /// <param name="pcCodePage">The Windows code page for names that are not UTF-8.</param>
    public static MidiSong Read(byte[] bytes, List<string> warnings, int pcCodePage)
    {
        bytes = WithRightTrackLengths(WithoutRiffWrapper(bytes));
        var cutShort = FindCutShort(bytes);
        bool nothingToRead = cutShort?.BytesRead < HeaderLength;
        if (nothingToRead || (cutShort != null && OnCutShortFile == CutShortOutcome.FailTheSong))
        {
            throw new InvalidDataException(ReadFailures.CutShort);
        }

        // Only the import needs the end marks: the Editor's Play writes the files it reads again, so it reads them without.
        var settings = TolerantReadingFor(pcCodePage);
        settings.EndOfTrackStoringPolicy = EndOfTrackStoringPolicy.Store;
        var file = ReadFile(bytes, settings);
        var song = SongOf(file);
        MidiLeftOut.Warn(InTimeOrder(file.GetTrackChunks()), warnings);
        WarnAboutUnknownInstruments(song, warnings);
        WarnAboutUnendedNotes(song, warnings);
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
        AddTexts(song, file);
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
            throw new InvalidDataException("This MIDI file gives a beat no length, so its timing cannot be read.");
        }

        var chunks = file.GetTrackChunks().ToList();
        var karaokeTexts = KaraokeTexts(chunks);
        var song = new MidiSong
        {
            Title = FindTitle(chunks, karaokeTexts.FirstOrDefault() ?? ""),
            Artist = karaokeTexts.ElementAtOrDefault(1) ?? "",
            TicksPerQuarter = division.TicksPerQuarterNote,
            EndTick = LatestEndMark(file),
            NoteTracksEndTick = PartEnd.ShortestMarkOfNoteTracks(file),
        };
        var tempoMap = file.GetTempoMap();
        AddTimeSignatures(song, tempoMap);
        AddTempos(song, tempoMap);
        return song;
    }

    /// <summary>Reads the bytes with <see cref="TolerantReading"/> into the library's file.</summary>
    internal static MidiFile ReadFile(byte[] bytes) => ReadFile(bytes, TolerantReading);

    private static MidiFile ReadFile(byte[] bytes, ReadingSettings settings)
    {
        using var stream = new MemoryStream(bytes);
        return MidiFile.Read(stream, settings);
    }

    private static long LatestEndMark(MidiFile file) => file.GetTrackChunks()
        .SelectMany(chunk => chunk.GetTimedEvents())
        .Where(timed => timed.Event is EndOfTrackEvent)
        .Select(timed => timed.Time)
        .DefaultIfEmpty(0)
        .Max();

    /// <summary>The events of the tracks as they are heard; events of one tick keep the order of their tracks.</summary>
    private static List<TimedEvent> InTimeOrder(IEnumerable<TrackChunk> chunks) =>
        [.. chunks.SelectMany(chunk => chunk.GetTimedEvents()).OrderBy(timed => timed.Time)];

    /// <summary>True when the file stops before the tracks it announces are complete.</summary>
    public static bool EndsEarly(byte[] bytes) => FindCutShort(WithRightTrackLengths(WithoutRiffWrapper(bytes))) != null;

    /// <summary>
    /// A track whose stated length is too small would lose its last notes without a word. Such a length is put right in a copy of the
    /// bytes, up to the track's end mark; a file with right lengths is given back as it is. Only the chunk heads are looked at, and the
    /// bytes of a wrong track are walked once.
    /// </summary>
    private static byte[] WithRightTrackLengths(byte[] bytes)
    {
        if (bytes.Length < HeaderLength)
        {
            return bytes;
        }

        byte[] repaired = bytes;
        long offset = ChunkHeaderLength + Math.Max(HeaderDataLength, ReadLength(bytes, LengthOffset));
        while (offset + ChunkHeaderLength <= bytes.Length)
        {
            int start = (int)offset + ChunkHeaderLength;
            long end = start + ReadLength(bytes, (int)offset + LengthOffset);
            bool isTooSmall = IsTrackHead(bytes, (int)offset) && end < bytes.Length && !EndsATrack(bytes, start, (int)end) && !IsTrackHead(bytes, (int)end);
            if (isTooSmall)
            {
                int rightEnd = FindEndOfTrack(bytes, start);
                // No end mark, or one inside the stated length: nothing says where this track really ends.
                if (rightEnd <= end)
                {
                    return repaired;
                }

                repaired = ReferenceEquals(repaired, bytes) ? [.. bytes] : repaired;
                BinaryPrimitives.WriteInt32BigEndian(repaired.AsSpan((int)offset + LengthOffset), rightEnd - start);
                end = rightEnd;
            }

            offset = end;
        }

        return repaired;
    }

    private static bool IsTrackHead(byte[] bytes, int offset) =>
        offset + LengthOffset <= bytes.Length && bytes.AsSpan(offset, LengthOffset).SequenceEqual("MTrk"u8);

    private static bool EndsATrack(byte[] bytes, int start, int end) =>
        end - start >= EndOfTrackLength && bytes[end - 3] == 0xFF && bytes[end - 2] == 0x2F && bytes[end - 1] == 0x00;

    /// <summary>The place behind the first end mark that another track or the end of the file follows; -1 when there is none.</summary>
    private static int FindEndOfTrack(byte[] bytes, int start)
    {
        for (int end = start + EndOfTrackLength; end <= bytes.Length; end++)
        {
            if (EndsATrack(bytes, start, end) && (end == bytes.Length || IsTrackHead(bytes, end)))
            {
                return end;
            }
        }

        return -1;
    }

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
    /// that never set an instrument stay apart, since nothing says they are the same instrument. In a file with only one
    /// track all instruments stand in it, so fewer channels are joined there (<see cref="KeepInstrumentsApart"/>).
    /// </summary>
    private static void AddParts(MidiSong song, MidiFile file)
    {
        var chunks = file.GetTrackChunks().ToList();
        var allEvents = InTimeOrder(chunks);
        AddKeys(song, allEvents);
        var wheel = new MidiWheel(allEvents, Building.BeatChunker.TicksPerQuarter / (double)song.TicksPerQuarter);
        for (int chunkIndex = 0; chunkIndex < chunks.Count; chunkIndex++)
        {
            var chunk = chunks[chunkIndex];
            var ownEvents = InTimeOrder([chunk]);
            var notes = MidiUnendedNotes.NotesOf(chunk, ownEvents, out int heldToTheEnd);
            song.NotesHeldToTheEnd += heldToTheEnd;
            // The key depends on the channel only, and finding it walks the events of every track: once per channel, not once per note.
            var keyOfChannel = KeysOfChannels(notes, ownEvents, allEvents);
            if (chunks.Count == 1)
            {
                KeepInstrumentsApart(keyOfChannel, notes, wheel);
            }

            var instruments = notes
                .GroupBy(note => keyOfChannel[note.Channel])
                .ToList();
            string chunkName = TrackName(chunk);
            bool hasUnknownInstrument = keyOfChannel.Count == 1 && LeavesInstrumentOpen(notes[0].Channel, allEvents);
            if (hasUnknownInstrument && KeyNamedBy(chunkName, notes) is { } named)
            {
                instruments = notes.GroupBy(_ => named).ToList();
                hasUnknownInstrument = false;
            }

            // The name of the only track of a file is the song's name, so it names no instrument when the track holds several.
            string nameOfParts = chunks.Count == 1 && instruments.Count > 1 ? "" : chunkName;
            foreach (var instrumentNotes in instruments)
            {
                int firstChannel = instrumentNotes.Min(note => note.Channel) + 1;
                var partNotes = instrumentNotes.ToList();
                var part = new MidiPart
                {
                    Name = PartName(nameOfParts, chunkIndex, instrumentNotes.Key, instruments.Count > 1, firstChannel, song.Parts),
                    Program = instrumentNotes.Key.Program,
                    IsDrums = instrumentNotes.Key.IsDrums,
                    HasUnknownInstrument = hasUnknownInstrument,
                    Volume = MidiChannelLevels.ValueOf(MidiChannelLevels.VolumeController, partNotes, ownEvents, allEvents),
                    Balance = MidiChannelLevels.ValueOf(MidiChannelLevels.PanController, partNotes, ownEvents, allEvents),
                };
                part.Notes.AddRange(instrumentNotes.Select(note => NoteOf(note, part.IsDrums, wheel)));
                if (!part.IsDrums)
                {
                    var channels = instrumentNotes.Select(note => (int)note.Channel).Distinct();
                    long firstNote = instrumentNotes.Min(note => note.Time);
                    part.ProgramChanges.AddRange(MidiInstruments.Later(allEvents, channels, firstNote, part.Program));
                }

                song.Parts.Add(part);
            }
        }
    }

    /// <summary>
    /// In a file with only one track the same sound does not say the same instrument (two guitars of a song). Channels stay joined only when the next one is
    /// the helper channel for bends of the one before, or when they are one guitar or bass with a channel for each string.
    /// </summary>
    private static void KeepInstrumentsApart(Dictionary<int, InstrumentKey> keys, List<Melanchall.DryWetMidi.Interaction.Note> notes, MidiWheel wheel)
    {
        var notesOf = notes.ToLookup(note => (int)note.Channel);
        var joinable = keys.Keys.Where(channel => !keys[channel].IsDrums && keys[channel].Channel == JoinedChannels).Order().ToList();
        var leaderOf = joinable.ToDictionary(channel => channel, channel => channel);
        JoinStringChannels(leaderOf, keys, notesOf);
        JoinBendChannels(leaderOf, keys, notesOf, wheel);
        foreach (var (channel, leader) in leaderOf)
        {
            keys[channel] = keys[channel] with { Channel = leader };
        }
    }

    private static void JoinStringChannels(
        Dictionary<int, int> leaderOf, Dictionary<int, InstrumentKey> keys, ILookup<int, Melanchall.DryWetMidi.Interaction.Note> notesOf)
    {
        var strings = leaderOf.Keys
            .Where(channel => InstrumentFamilies.OfProgram(keys[channel].Program) is InstrumentFamily.Guitars or InstrumentFamily.Bass)
            .Where(channel => !HasTwoNotesAtOnce(notesOf[channel]))
            .ToHashSet();
        var taken = new HashSet<int>();
        foreach (int first in strings.Order().Where(channel => !taken.Contains(channel)))
        {
            List<int> run = [first];
            while (strings.Contains(NextChannel(run[^1])) && keys[NextChannel(run[^1])] == keys[first])
            {
                run.Add(NextChannel(run[^1]));
            }

            taken.UnionWith(run);
            if (run.Count is >= FewestStringChannels and <= MostStringChannels)
            {
                run.ForEach(channel => leaderOf[channel] = first);
            }
        }
    }

    private static void JoinBendChannels(
        Dictionary<int, int> leaderOf, Dictionary<int, InstrumentKey> keys, ILookup<int, Melanchall.DryWetMidi.Interaction.Note> notesOf, MidiWheel wheel)
    {
        foreach (int channel in leaderOf.Keys.Order().ToList())
        {
            int next = NextChannel(channel);
            if (leaderOf.ContainsKey(next) && keys[next] == keys[channel] && IsMostlyBent(notesOf[next], wheel) && !IsMostlyBent(notesOf[channel], wheel))
            {
                leaderOf[next] = leaderOf[channel];
            }
        }
    }

    // The drum channel is no channel of a guitar.
    private static int NextChannel(int channel) => channel + 1 == DrumChannel ? channel + 2 : channel + 1;

    private static bool HasTwoNotesAtOnce(IEnumerable<Melanchall.DryWetMidi.Interaction.Note> notes)
    {
        long end = 0;
        foreach (var note in notes.OrderBy(note => note.Time))
        {
            if (note.Time < end)
            {
                return true;
            }

            end = note.Time + note.Length;
        }

        return false;
    }

    private static bool IsMostlyBent(IEnumerable<Melanchall.DryWetMidi.Interaction.Note> notes, MidiWheel wheel)
    {
        var all = notes.ToList();
        int bent = all.Count(note => wheel.CurveOf(note.Channel, note.Time, note.Time + note.Length).Any(point => point.Value != 0));
        return bent * 2 > all.Count;
    }

    private static bool LeavesInstrumentOpen(int channel, List<TimedEvent> allEvents) =>
        channel != DrumChannel && MidiInstruments.ChangesOf(allEvents, channel).Count == 0;

    /// <summary>The instrument the track name names, for a channel that sets none; null when the name names none that can be told.</summary>
    private static InstrumentKey? KeyNamedBy(string name, List<Melanchall.DryWetMidi.Interaction.Note> notes)
    {
        if (InstrumentFamilies.NamesSingerOrWind(name))
        {
            return null;
        }

        // Before the bass, because of "Bass Drum".
        if (InstrumentFamilies.NamesDrums(name))
        {
            int drumSounds = notes.Count(note => note.NoteNumber >= MidiToAlphaTex.LowestDrumSound && note.NoteNumber <= MidiToAlphaTex.HighestDrumSound);
            return drumSounds >= notes.Count * SmallestDrumShare ? new InstrumentKey(true, DefaultProgram, JoinedChannels) : null;
        }

        return ProgramNamedBy(name) is { } found ? new InstrumentKey(false, found, JoinedChannels) : null;
    }

    /// <summary>The sound of a bass or a guitar a track name names; null for every other name, also that of a singer or a wind instrument.</summary>
    internal static int? ProgramNamedBy(string name)
    {
        if (InstrumentFamilies.NamesSingerOrWind(name))
        {
            return null;
        }

        return InstrumentFamilies.FamilyNamedBy(name) switch
        {
            InstrumentFamily.Bass => FingeredBassProgram,
            InstrumentFamily.Guitars => Editing.AddTrackChoices.DefaultProgram,
            _ => null,
        };
    }

    private static void WarnAboutUnendedNotes(MidiSong song, List<string> warnings)
    {
        if (song.NotesHeldToTheEnd == 0)
        {
            return;
        }

        string notes = Counts.Of(song.NotesHeldToTheEnd, "note");
        string were = song.NotesHeldToTheEnd == 1 ? "was" : "were";
        warnings.Add($"{notes} had no end in this file and {were} held to the end of the track.");
    }

    private static void WarnAboutUnknownInstruments(MidiSong song, List<string> warnings)
    {
        var names = song.Parts.Where(part => part.HasUnknownInstrument && part.Notes.Count > 0).Select(part => part.Name).ToList();
        if (names.Count == 0)
        {
            return;
        }

        warnings.Add(UnknownInstrumentSentence(names));
    }

    internal static string UnknownInstrumentSentence(List<string> names)
    {
        string which = names.Count == 1 ? names[0] : $"{string.Join(", ", names.SkipLast(1))} and {names[^1]}";
        string rest = names.Count == 1 ? "is, so it is" : "are, so they are";
        return $"The file does not say which instrument {which} {rest} written as piano notes without a tab.";
    }

    /// <summary>Channel = JoinedChannels when channels that set this instrument are one part.</summary>
    private readonly record struct InstrumentKey(bool IsDrums, int Program, int Channel);

    private const int JoinedChannels = -1;
    private const int DefaultProgram = 0;
    private const int FingeredBassProgram = 33;

    // A track named for drums is one when at least this share of its notes are drum sounds.
    private const double SmallestDrumShare = 0.9;

    private static MidiNote NoteOf(Melanchall.DryWetMidi.Interaction.Note note, bool isDrums, MidiWheel wheel)
    {
        long end = note.Time + note.Length;
        var curve = isDrums ? [] : wheel.CurveOf(note.Channel, note.Time, end);
        return new MidiNote(note.Time, end, note.NoteNumber, note.Velocity) { Wheel = curve };
    }

    private static void AddTexts(MidiSong song, MidiFile file)
    {
        foreach (var timed in InTimeOrder(file.GetTrackChunks()))
        {
            var list = timed.Event switch
            {
                MarkerEvent => song.Markers,
                TextEvent => song.Texts,
                _ => null,
            };
            string text = list is null ? "" : Readable(((BaseTextEvent)timed.Event).Text ?? "");
            if (text.Length > 0)
            {
                list!.Add(new MidiText(timed.Time, text));
            }
        }
    }

    private static void AddKeys(MidiSong song, List<TimedEvent> allEvents)
    {
        const int MinorScale = 1;
        foreach (var timed in allEvents)
        {
            if (timed.Event is KeySignatureEvent key)
            {
                song.Keys.Add(new MidiKey(timed.Time, key.Key, key.Scale == MinorScale));
            }
        }
    }

    /// <summary>The instrument of each channel that has notes in this track, as it is at the channel's first note.</summary>
    private static Dictionary<int, InstrumentKey> KeysOfChannels(
        List<Melanchall.DryWetMidi.Interaction.Note> notes, List<TimedEvent> ownEvents, List<TimedEvent> allEvents)
    {
        var firstNotes = notes.GroupBy(note => (int)note.Channel).ToDictionary(channel => channel.Key, channel => channel.Min(note => note.Time));
        var ownChanges = firstNotes.Keys.ToDictionary(channel => channel, channel => MidiInstruments.ChangesOf(ownEvents, channel));
        var keys = new Dictionary<int, InstrumentKey>();
        foreach (var (channel, firstNote) in firstNotes)
        {
            var own = ownChanges[channel];
            // Channels that get the same instruments at the same times are one instrument (a guitar and its channel for bent notes),
            // so they start together.
            long start = own.Count == 0 ? firstNote : firstNotes.Where(other => ownChanges[other.Key].SequenceEqual(own)).Min(other => other.Value);
            int? program = MidiInstruments.AtFirstNote(own, MidiInstruments.ChangesOf(allEvents, channel), start);
            keys[channel] = KeyFor(channel, program);
        }

        return keys;
    }

    /// <summary>A channel that never sets an instrument plays piano (0) and stays a part of its own.</summary>
    private static InstrumentKey KeyFor(int channel, int? program)
    {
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

    private static string TrackName(TrackChunk chunk) =>
        Readable(chunk.Events.OfType<SequenceTrackNameEvent>().FirstOrDefault()?.Text ?? "");

    // Some programs end a text with a zero byte; the song reader would take it for the end of the whole song.
    private static string Readable(string text) => string.Concat(text.Where(character => !char.IsControl(character))).Trim();

    /// <summary>
    /// The title of a karaoke file stands in its texts. Other MIDI files keep it as the name of the first track: the only track, or
    /// one without notes in front of the instruments.
    /// </summary>
    private static string FindTitle(List<TrackChunk> chunks, string karaokeTitle)
    {
        if (karaokeTitle.Length > 0)
        {
            return karaokeTitle;
        }

        if (chunks.Count == 0 || (chunks.Count > 1 && chunks[0].GetNotes().Count > 0))
        {
            return "";
        }

        string name = TrackName(chunks[0]);
        return name.Equals(KaraokeTrackName, StringComparison.OrdinalIgnoreCase) ? "" : name;
    }

    /// <summary>The texts that start with "@T", without the mark: the first is the title, the second names the singer.</summary>
    private static List<string> KaraokeTexts(List<TrackChunk> chunks) =>
        [.. chunks.SelectMany(chunk => chunk.Events.OfType<TextEvent>())
            .Select(text => Readable(text.Text ?? ""))
            .Where(text => text.StartsWith(KaraokeTitleMark, StringComparison.Ordinal))
            .Select(text => text[KaraokeTitleMark.Length..].Trim())];
}
