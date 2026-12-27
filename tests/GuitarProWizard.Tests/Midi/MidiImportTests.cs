using System.Buffers.Binary;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Midi;

public class MidiImportTests
{
    private const int Quarter = 480;
    private const int Bar = Quarter * 4;

    [Fact]
    public void Import_KeepsTracksTuningsTimeSignaturesAndTempo()
    {
        var warnings = new List<string>();

        var score = SavedAndReloaded(BandMidi(), warnings);

        Assert.Equal("My Song", score.Title);
        Assert.Equal(["Guitar", "Bass", "Drums", "Piano"], TrackSongs.Names(score));
        Assert.Equal(6, score.Tracks[0].Staves[0].Tuning.Count);
        Assert.Equal(4, score.Tracks[1].Staves[0].Tuning.Count);
        Assert.True(score.Tracks[2].IsPercussion);
        Assert.Empty(score.Tracks[3].Staves[0].Tuning);
        Assert.Equal(3, score.MasterBars.Count);
        Assert.Equal(3, score.MasterBars[2].TimeSignatureNumerator);
        Assert.Equal(100, score.Tempo);
        Assert.Contains(score.MasterBars[1].TempoAutomations, automation => automation.Value == 140);
    }

    [Fact]
    public void Import_KeepsEveryPlaceableNoteAndFillsEveryBar()
    {
        var warnings = new List<string>();

        var score = SavedAndReloaded(BandMidi(), warnings);

        var guitarStarts = TrackSongs.Notes(score.Tracks[0]).Where(note => !note.IsTieDestination).Select(note => note.RealValue).Order();
        Assert.Equal([40, 40, 43, 45, 45, 47, 52, 64], guitarStarts);
        Assert.Contains(TrackSongs.Notes(score.Tracks[0]), note => note.IsTieDestination && note.RealValue == 43);
        Assert.Equal([36, 38, 42, 42], TrackSongs.SortedPitches(score.Tracks[2]));
        Assert.Contains(warnings, warning => warning.StartsWith("Drums: 1 note could not be written", StringComparison.Ordinal));
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void Import_NamesTheBarsOfNotesThatWereLeftOut()
    {
        var warnings = new List<string>();

        _ = SavedAndReloaded(BandMidi(), warnings);

        // The unknown drum sound (27) is played in the middle of the first bar.
        Assert.Contains("Drums: 1 note could not be written (drum sounds the program does not know) and was left out of bar 1.", warnings);
    }

    [Fact]
    public void RoundTrip_ThroughTheAppsOwnMidi_KeepsThePitches()
    {
        var original = TrackSongs.GuitarBassDrums();
        byte[] midi = GuitarProWizard.Core.Export.MidiWriter.ToBytes(original);

        var score = SavedAndReloaded(midi, []);

        for (int track = 0; track < original.Tracks.Count; track++)
        {
            Assert.Equal(TrackSongs.SortedPitches(original.Tracks[track]), TrackSongs.SortedPitches(score.Tracks[track]));
        }
    }

    [Fact]
    public async Task Batch_ReadsMidiFilesLikeGuitarProFiles()
    {
        using var temp = new TempFolder("midi");
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        File.WriteAllBytes(Path.Combine(input, "band.mid"), BandMidi());
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var band = Assert.Single(result.Files);
        Assert.Equal(FileStatus.Success, band.Status);
        Assert.True(File.Exists(band.Parts[0].Outputs[0]));
    }

    [Fact]
    public async Task Batch_MidiWithLeftOutNotes_IsSavedAndShowsDoneCheck()
    {
        using var temp = new TempFolder("midi-check");
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        File.WriteAllBytes(Path.Combine(input, "band.mid"), BandMidi());
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var band = Assert.Single(result.Files);
        Assert.Equal(FileStatus.Success, band.Status);
        Assert.Equal(DoneKind.Check, band.DoneKind);
        Assert.Equal("Done, check", StatusWords.Of(band.Status, band.DoneKind));
        Assert.Equal(1, result.NeedingCheck);
    }

    [Fact]
    public void Import_SongThatStartsInThreeFour()
    {
        var conductor = Chunk((0, new TimeSignatureEvent(3, 4)), (0, new SetTempoEvent(500_000)));
        var guitar = NoteChunk("Guitar", channel: 0, program: 30, (0, 3 * Quarter, 45), (3 * Quarter, 4 * Quarter, 47));
        var file = new MidiFile(conductor, guitar) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };

        var score = SavedAndReloaded(BytesOf(file), []);

        Assert.Equal(2, score.MasterBars.Count);
        Assert.Equal(3, score.MasterBars[0].TimeSignatureNumerator);
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void Import_AChangeOnABarLineAfterASlowDown_SetsTheTempoBack()
    {
        // 120, 90 from the third beat of bar 4, 120 again at bar 5.
        var conductor = Chunk(
            (0, new SetTempoEvent(500_000)),
            (3 * Bar + 2 * Quarter, new SetTempoEvent(666_667)),
            (4 * Bar, new SetTempoEvent(500_000)));
        var guitar = NoteChunk("Guitar", channel: 0, program: 30, (0, 8 * Bar, 45));
        var file = new MidiFile(conductor, guitar) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };

        var score = SavedAndReloaded(BytesOf(file), []);

        Assert.Equal(8, score.MasterBars.Count);
        Assert.Equal(["120-120", "120-120", "120-120", "120-90", "120-120", "120-120", "120-120", "120-120"], TemposAtStartAndEnd(score));
        Assert.Equal([1, 0, 0, 1, 1, 0, 0, 0], score.MasterBars.Select(masterBar => masterBar.TempoAutomations.Count));
    }

    /// <summary>The tempo in force at the start and at the end of each bar.</summary>
    private static List<string> TemposAtStartAndEnd(Score score)
    {
        var tempos = new List<string>();
        double inForce = 0;
        foreach (var masterBar in score.MasterBars)
        {
            var marks = masterBar.TempoAutomations.OrderBy(mark => mark.RatioPosition).ToList();
            double start = marks.Count > 0 && marks[0].RatioPosition == 0 ? marks[0].Value : inForce;
            inForce = marks.Count > 0 ? marks[^1].Value : inForce;
            tempos.Add($"{start}-{inForce}");
        }

        return tempos;
    }

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 4)]
    public void Import_JoinsChannelsOfTheSameInstrumentAndNamesUnnamedTracks(bool firstChannelSlidesOnce, int guitarNotes)
    {
        // One unnamed MIDI track: a guitar on channels 1 and 2 (bent notes on the second channel) plus a bass on channel 3.
        var events = new List<(long Tick, MidiEvent Event)>
        {
            (0, new ProgramChangeEvent((SevenBitNumber)30) { Channel = (FourBitNumber)0 }),
            (0, new ProgramChangeEvent((SevenBitNumber)30) { Channel = (FourBitNumber)1 }),
            (0, new ProgramChangeEvent((SevenBitNumber)33) { Channel = (FourBitNumber)2 }),
        };
        foreach (var (channel, pitch, start) in new[] { (0, 52, 0L), (1, 55, (long)Quarter), (2, 28, 0L) })
        {
            events.Add((start, new NoteOnEvent((SevenBitNumber)pitch, (SevenBitNumber)100) { Channel = (FourBitNumber)channel }));
            events.Add((start + Quarter, new NoteOffEvent((SevenBitNumber)pitch, (SevenBitNumber)0) { Channel = (FourBitNumber)channel }));
        }

        // The second channel is the guitar's helper for bent notes.
        events.Add(MidiTestFiles.Wheel(Quarter + 10, 2000, channel: 1));
        events.Add(MidiTestFiles.Wheel(2 * Quarter, 0, channel: 1));
        if (firstChannelSlidesOnce)
        {
            events.AddRange(MidiTestFiles.NoteEvents(2 * Quarter, 3 * Quarter, 53));
            events.AddRange(MidiTestFiles.NoteEvents(3 * Quarter, 4 * Quarter, 54));
            events.Add(MidiTestFiles.Wheel(2 * Quarter + 10, 1000));
            events.Add(MidiTestFiles.Wheel(2 * Quarter + 200, 0));
        }

        var file = new MidiFile(Chunk([.. events])) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };
        using var stream = new MemoryStream();
        // Format 0 keeps all channels in one MIDI track, as many older files do.
        file.Write(stream, MidiFileFormat.SingleTrack);

        var song = MidiFileReader.Read(stream.ToArray());

        Assert.Equal(["Distortion Guitar, channel 1", "Electric Bass (finger), channel 3"], song.Parts.Select(part => part.Name));
        Assert.Equal(guitarNotes, song.Parts[0].Notes.Count);
    }

    [Fact]
    public void Import_FindsTheInstrumentOfAChannelInAnotherTrackOnceForAllItsNotes()
    {
        // Track 1 has the notes of channels 1, 2 and 10 and sets no instrument; track 2 sets the guitar of channel 1 and has no notes.
        var notes = Chunk(
            (0, new NoteOnEvent((SevenBitNumber)52, (SevenBitNumber)100) { Channel = (FourBitNumber)0 }),
            (Quarter, new NoteOffEvent((SevenBitNumber)52, (SevenBitNumber)0) { Channel = (FourBitNumber)0 }),
            (Quarter, new NoteOnEvent((SevenBitNumber)55, (SevenBitNumber)100) { Channel = (FourBitNumber)0 }),
            (2 * Quarter, new NoteOffEvent((SevenBitNumber)55, (SevenBitNumber)0) { Channel = (FourBitNumber)0 }),
            (0, new NoteOnEvent((SevenBitNumber)60, (SevenBitNumber)100) { Channel = (FourBitNumber)1 }),
            (Quarter, new NoteOffEvent((SevenBitNumber)60, (SevenBitNumber)0) { Channel = (FourBitNumber)1 }),
            (0, new NoteOnEvent((SevenBitNumber)36, (SevenBitNumber)100) { Channel = (FourBitNumber)9 }),
            (Quarter, new NoteOffEvent((SevenBitNumber)36, (SevenBitNumber)0) { Channel = (FourBitNumber)9 }));
        var instrument = Chunk((0, new ProgramChangeEvent((SevenBitNumber)30) { Channel = (FourBitNumber)0 }));
        var file = new MidiFile(notes, instrument) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };

        var song = MidiFileReader.Read(BytesOf(file));

        Assert.Equal(3, song.Parts.Count);
        Assert.Equal([30, 0, 0], song.Parts.Select(part => part.Program));
        Assert.Equal([false, false, true], song.Parts.Select(part => part.IsDrums));
        Assert.Equal([2, 1, 1], song.Parts.Select(part => part.Notes.Count));
    }

    [Fact]
    public void Import_GivesTheSixChannelsOfAFormat0FileSixDifferentNames()
    {
        // One unnamed MIDI track with six instruments: guitar, piano, bass, drums, violin and flute.
        var channels = new[] { (0, 24), (1, 0), (2, 33), (9, 0), (4, 40), (5, 73) };
        var events = new List<(long Tick, MidiEvent Event)>();
        foreach (var (channel, program) in channels)
        {
            events.Add((0, new ProgramChangeEvent((SevenBitNumber)program) { Channel = (FourBitNumber)channel }));
            events.Add((0, new NoteOnEvent((SevenBitNumber)45, (SevenBitNumber)100) { Channel = (FourBitNumber)channel }));
            events.Add((Quarter, new NoteOffEvent((SevenBitNumber)45, (SevenBitNumber)0) { Channel = (FourBitNumber)channel }));
        }

        var file = new MidiFile(Chunk([.. events])) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };
        using var stream = new MemoryStream();
        file.Write(stream, MidiFileFormat.SingleTrack);

        var song = MidiFileReader.Read(stream.ToArray());

        Assert.Equal(6, song.Parts.Select(part => part.Name).Distinct().Count());
        Assert.Contains("Electric Bass (finger), channel 3", song.Parts.Select(part => part.Name));
        Assert.Contains("Drums, channel 10", song.Parts.Select(part => part.Name));
    }

    [Fact]
    public void Import_CutShortFile_LoadsWhatIsThereAndWarnsAboutTheMissingBytes()
    {
        byte[] whole = BandMidi();
        byte[] cut = whole[..(whole.Length * 6 / 10)];
        var cutWarnings = new List<string>();
        var wholeWarnings = new List<string>();

        var score = MidiImporter.ToScore(cut, cutWarnings);
        MidiImporter.ToScore(whole, wholeWarnings);

        Assert.NotEmpty(score.Tracks);
        var warning = Assert.Single(cutWarnings, text => text.Contains("ends early", StringComparison.Ordinal));
        Assert.StartsWith("This MIDI file ends early (", warning, StringComparison.Ordinal);
        Assert.Contains($"({cut.Length} of about ", warning, StringComparison.Ordinal);
        Assert.EndsWith("may be missing.", warning, StringComparison.Ordinal);
        Assert.DoesNotContain(wholeWarnings, text => text.Contains("ends early", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Batch_CutShortMidi_IsSavedAndShowsDoneCheckWithThePlainWarning()
    {
        using var temp = new TempFolder("midi-cut");
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        byte[] whole = BandMidi();
        File.WriteAllBytes(Path.Combine(input, "cut.mid"), whole[..(whole.Length * 6 / 10)]);
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var song = Assert.Single(result.Files);
        Assert.Equal(FileStatus.Success, song.Status);
        Assert.Equal(DoneKind.Check, song.DoneKind);
        Assert.Contains(ReportRows.Of(song)[0].Warnings, warning => warning.StartsWith("This MIDI file ends early", StringComparison.Ordinal));
        Assert.Equal("Done, check", StatusWords.Of(song.Status, song.DoneKind));
    }

    [Fact]
    public void Import_FileCutBetweenTwoTracks_NamesTheMissingTracks()
    {
        var conductor = Chunk((0, new SetTempoEvent(500_000)));
        var guitar = NoteChunk("Guitar", channel: 0, program: 30, (0, Quarter, 40));
        var bass = NoteChunk("Bass", channel: 1, program: 33, (0, Quarter, 28));
        byte[] whole = BytesOf(new MidiFile(conductor, guitar, bass) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) });
        // The header announces 3 tracks; the file stops where the third one starts.
        int headerLength = 14;
        int conductorLength = (whole[headerLength + 4] << 24) | (whole[headerLength + 5] << 16) | (whole[headerLength + 6] << 8) | whole[headerLength + 7];
        int guitarStart = headerLength + 8 + conductorLength;
        int guitarLength = (whole[guitarStart + 4] << 24) | (whole[guitarStart + 5] << 16) | (whole[guitarStart + 6] << 8) | whole[guitarStart + 7];
        byte[] cut = whole[..(guitarStart + 8 + guitarLength)];
        var warnings = new List<string>();

        var score = MidiImporter.ToScore(cut, warnings);

        Assert.Equal(["Guitar"], TrackSongs.Names(score));
        Assert.Contains(" and 1 track may be missing.", Assert.Single(warnings, text => text.Contains("ends early", StringComparison.Ordinal)), StringComparison.Ordinal);
    }

    [Fact]
    public void Import_CompleteFilesThatLookOddAreNotCalledCutShort()
    {
        byte[] midi = BandMidi();
        byte[] riffWithInfo = [.. RiffWrapped(midi), .. "LIST"u8, .. BitConverter.GetBytes(4), .. "INFO"u8];
        byte[] withGarbage = [.. midi, .. Enumerable.Repeat((byte)0xFF, 16)];
        byte[] lastTrackTooLong = (byte[])midi.Clone();
        // The last track says it is 100 bytes longer than it is, but it ends with its end-of-track mark.
        int lastTrack = lastTrackTooLong.AsSpan().LastIndexOf("MTrk"u8);
        int stated = (lastTrackTooLong[lastTrack + 4] << 24) | (lastTrackTooLong[lastTrack + 5] << 16) | (lastTrackTooLong[lastTrack + 6] << 8) | lastTrackTooLong[lastTrack + 7];
        lastTrackTooLong[lastTrack + 6] = (byte)((stated + 100) >> 8);
        lastTrackTooLong[lastTrack + 7] = (byte)(stated + 100);

        foreach (byte[] file in new[] { riffWithInfo, withGarbage, lastTrackTooLong })
        {
            var warnings = new List<string>();

            MidiImporter.ToScore(file, warnings);

            Assert.DoesNotContain(warnings, text => text.Contains("ends early", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Import_UnnamedTrackKeepsTheFamilyOfItsSound_ForEveryGeneralMidiProgram()
    {
        // The instrument name now in a track's name must not move a track to another family (a name with "voice" in it did).
        for (int program = 0; program < 128; program++)
        {
            var file = new MidiFile(Chunk(
                (0, new ProgramChangeEvent((SevenBitNumber)program) { Channel = (FourBitNumber)0 }),
                (0, new NoteOnEvent((SevenBitNumber)60, (SevenBitNumber)100) { Channel = (FourBitNumber)0 }),
                (Quarter, new NoteOffEvent((SevenBitNumber)60, (SevenBitNumber)0) { Channel = (FourBitNumber)0 })))
            { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };

            var track = MidiImporter.ToScore(BytesOf(file), []).Tracks[0];

            Assert.True(
                Core.Music.InstrumentFamilies.OfProgram(program) == Core.Music.InstrumentFamilies.Of(track),
                $"Program {program} ({track.Name}) is filed under {Core.Music.InstrumentFamilies.Of(track)}");
        }
    }

    private static byte[] RiffWrapped(byte[] midi) =>
        [.. "RIFF"u8, .. BitConverter.GetBytes(midi.Length + 12), .. "RMID"u8, .. "data"u8, .. BitConverter.GetBytes(midi.Length), .. midi];

    [Fact]
    public void Import_ReadsAMidiFileInsideARiffWrapper()
    {
        byte[] midi = BandMidi();
        byte[] riffSize = BitConverter.GetBytes(midi.Length + 12);
        byte[] dataSize = BitConverter.GetBytes(midi.Length);
        byte[] wrapped = [.. "RIFF"u8, .. riffSize, .. "RMID"u8, .. "data"u8, .. dataSize, .. midi];

        var score = SavedAndReloaded(wrapped, []);

        Assert.True(MidiImporter.IsMidi(wrapped));
        Assert.Equal(TrackSongs.Names(SavedAndReloaded(midi, [])), TrackSongs.Names(score));
    }

    [Fact]
    public void Import_WritesTripletsAsTripletsAndUnevenSixteenthsAsSixteenths()
    {
        const int Third = Quarter / 3;
        const int Sixteenth = Quarter / 4;
        // Beat 1: three eighth-note triplets. Beat 2: four sixteenths played slightly early or late.
        var guitar = NoteChunk("Guitar", channel: 0, program: 30,
            (0, Third, 40), (Third, 2 * Third, 42), (2 * Third, Quarter, 43),
            (Quarter, Quarter + Sixteenth, 45), (Quarter + Sixteenth + 8, Quarter + 2 * Sixteenth, 47),
            (Quarter + 2 * Sixteenth - 6, Quarter + 3 * Sixteenth, 48), (Quarter + 3 * Sixteenth + 5, 2 * Quarter, 50));
        var file = new MidiFile(guitar) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };

        var score = SavedAndReloaded(BytesOf(file), []);

        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Where(beat => !beat.IsRest).ToList();
        Assert.Equal([0.0, 320, 640, 960, 1200, 1440, 1680], beats.Select(beat => beat.PlaybackStart));
        Assert.All(beats.Take(3), beat => Assert.Equal(3, beat.TupletNumerator));
        Assert.All(beats.Skip(3), beat => Assert.False(beat.HasTuplet));
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void Import_SongEndingOnDrumTriplets()
    {
        // The last hit (second note of a triplet) has no next hit, so its written length must still fit the next beat's grid.
        const int Third = Quarter / 3;
        var drums = NoteChunk("Drums", channel: 9, program: 0, (0, 60, 36), (Third, Third + 60, 38));
        var file = new MidiFile(drums) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };

        var score = SavedAndReloaded(BytesOf(file), []);

        Assert.Equal([36, 38], TrackSongs.SortedPitches(score.Tracks[0]));
        AssertEveryBarIsFull(score);
    }

    [Theory]
    [InlineData(40, 6, Duration.ThirtySecond, true)] // 32nd-note triplets in half a beat
    [InlineData(30, 8, Duration.SixtyFourth, false)]
    [InlineData(30, 16, Duration.SixtyFourth, false)] // a whole beat of 64th notes
    public void Import_AFastRun_KeepsItsOrderWithOneNoteToAPlace(int ticksPerNote, int count, Duration value, bool isTriplet)
    {
        var notes = Enumerable.Range(0, count).Select(index => ((long)index * ticksPerNote, (long)(index + 1) * ticksPerNote, 60 + index));
        var warnings = new List<string>();

        var score = SavedAndReloaded(PianoMidi([.. notes]), warnings);

        var beats = PlayedBeats(score, bar: 0);
        Assert.Equal(Enumerable.Range(0, count).Select(index => 60.0 + index), beats.Select(beat => Assert.Single(beat.Notes).RealValue));
        Assert.Equal(Enumerable.Range(0, count).Select(index => 2.0 * index * ticksPerNote), beats.Select(beat => beat.PlaybackStart));
        Assert.All(beats, beat => Assert.Equal((value, isTriplet), (beat.Duration, beat.HasTuplet)));
        Assert.Empty(warnings);
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void Import_OneFastTripletGroup_IsFilledWithTripletRestsAndTheEighthBesideItStaysAnEighth()
    {
        var score = SavedAndReloaded(PianoMidi((0, 40, 60), (40, 80, 62), (80, 120, 64), (240, 480, 65)), []);

        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        var tripletHalf = beats.Where(beat => beat.PlaybackStart < 480).ToList();
        Assert.All(tripletHalf, beat => Assert.True(beat.HasTuplet));
        Assert.Equal(480, tripletHalf.Sum(beat => beat.PlaybackDuration));
        var eighth = Assert.Single(beats, beat => beat.PlaybackStart == 480);
        Assert.Equal((Duration.Eighth, false, 1), (eighth.Duration, eighth.HasTuplet, eighth.Notes.Count));
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void Import_FastTripletsInATripletBeat_GetTheirOwnPlaces()
    {
        // Three 16th-note triplets, then two 32nd-note triplets; the second of these would be rounded on to the next beat's note.
        var midi = PianoMidi((0, 80, 60), (80, 160, 61), (160, 320, 62), (320, 400, 63), (400, 440, 64), (440, 480, 65), (480, 960, 66));
        var warnings = new List<string>();

        var score = SavedAndReloaded(midi, warnings);

        var beats = PlayedBeats(score, bar: 0);
        Assert.Equal([0.0, 160, 320, 640, 800, 880, 960], beats.Select(beat => beat.PlaybackStart));
        Assert.All(beats.Take(6), beat => Assert.True(beat.HasTuplet));
        Assert.Equal(960, beats.Take(6).Sum(beat => beat.PlaybackDuration));
        Assert.Empty(warnings);
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void Import_NineNotesInABeat_FitNoGridAndAreNamed()
    {
        var notes = Enumerable.Range(0, 9)
            .Select(index => ((long)Math.Round(index * Quarter / 9.0), (long)Math.Round((index + 1) * Quarter / 9.0), 60 + index));
        var warnings = new List<string>();

        var score = SavedAndReloaded(PianoMidi([.. notes]), warnings);

        Assert.EndsWith(": 2 notes in bar 1 were too fast to be written one after the other and stand on top of each other.", Assert.Single(warnings), StringComparison.Ordinal);
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices.SelectMany(voice => voice.Beats);
        Assert.DoesNotContain(beats, beat => beat.Duration == Duration.SixtyFourth);
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void Import_AChordStrummedWithin15Milliseconds_StaysOneChord()
    {
        var score = SavedAndReloaded(PianoMidi((0, 240, 48), (7, 240, 52), (14, 240, 55)), []);

        var chord = Assert.Single(PlayedBeats(score, bar: 0));
        Assert.Equal(3, chord.Notes.Count);
        Assert.Equal(Duration.Eighth, chord.Duration);
    }

    [Fact]
    public void Import_AChordPlayedLoosely_StaysOneChord_BecauseItsNotesAreHeldTogether()
    {
        // The notes start 26 and 27 ms apart, about a 64th note each.
        var score = SavedAndReloaded(PianoMidi((0, 480, 48), (25, 470, 52), (480, 960, 50), (506, 950, 53)), []);

        var chords = PlayedBeats(score, bar: 0).Where(beat => beat.PlaybackStart is 0 or 960).ToList();
        Assert.Equal([2, 2], chords.Select(beat => beat.Notes.Count));
        Assert.DoesNotContain(PlayedBeats(score, bar: 0), beat => beat.Duration == Duration.SixtyFourth);
    }

    [Fact]
    public void Import_AFastRunOverAHeldNote_KeepsItsOrder()
    {
        var midi = PianoMidi((0, 480, 36), (0, 30, 60), (30, 60, 62), (60, 90, 64), (90, 120, 65));

        var score = SavedAndReloaded(midi, []);

        var run = score.Tracks[0].Staves[0].Bars[0].Voices.SelectMany(voice => voice.Beats)
            .SelectMany(beat => beat.Notes).Where(note => note.RealValue >= 60 && !note.IsTieDestination).OrderBy(note => note.Beat.PlaybackStart);
        Assert.Equal([0.0, 60, 120, 180], run.Select(note => note.Beat.PlaybackStart));
    }

    [Fact]
    public void Import_AStrummedChordBesideAFastRun_StaysOneChord()
    {
        var midi = PianoMidi((0, 240, 48), (7, 240, 52), (14, 240, 55), (240, 270, 60), (270, 300, 62), (300, 330, 64), (330, 360, 65));
        var warnings = new List<string>();

        var score = SavedAndReloaded(midi, warnings);

        var beats = PlayedBeats(score, bar: 0);
        Assert.Equal([0.0, 480, 540, 600, 660], beats.Select(beat => beat.PlaybackStart));
        Assert.Equal([3, 1, 1, 1, 1], beats.Select(beat => beat.Notes.Count));
        Assert.Empty(warnings);
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void Import_AFastRollOnOneDrum_StaysAsItWas()
    {
        var drums = NoteChunk("Drums", channel: 9, program: 0, (0, 20, 38), (30, 50, 38), (60, 80, 38), (90, 110, 38));
        var warnings = new List<string>();

        var score = SavedAndReloaded(BytesOf(new MidiFile(drums) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) }), warnings);

        Assert.Equal([0.0, 120, 240], PlayedBeats(score, bar: 0).Select(beat => beat.PlaybackStart));
        Assert.EndsWith("1 hit was too close to another hit of the same drum to be written and was left out.", Assert.Single(warnings), StringComparison.Ordinal);
    }

    [Fact]
    public void Import_FastRunsInSevenEightWithATempoChange_FillEveryBar()
    {
        const int SevenEighths = Quarter * 7 / 2;
        var conductor = Chunk(
            (0, new TimeSignatureEvent(7, 8)),
            (0, new SetTempoEvent(500_000)),
            (SevenEighths, new SetTempoEvent(600_000)));
        // 32nd-note triplets in the last half beat of bar 1, 64th notes at the start of bar 2.
        var triplets = Enumerable.Range(0, 6).Select(index => (1440L + (index * 40), 1480L + (index * 40), 60 + index));
        var sixtyFourths = Enumerable.Range(0, 4).Select(index => ((long)SevenEighths + (index * 30), (long)SevenEighths + ((index + 1) * 30), 70 + index));
        var piano = NoteChunk("Piano", channel: 0, program: 0, [.. triplets, .. sixtyFourths]);
        var file = new MidiFile(conductor, piano) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };
        var warnings = new List<string>();

        var score = SavedAndReloaded(BytesOf(file), warnings);

        Assert.Equal(2, score.MasterBars.Count);
        Assert.Equal([2880.0, 2960, 3040, 3120, 3200, 3280], PlayedBeats(score, bar: 0).Select(beat => beat.PlaybackStart));
        Assert.Equal([0.0, 60, 120, 180], PlayedBeats(score, bar: 1).Select(beat => beat.PlaybackStart));
        Assert.Contains(score.MasterBars[1].TempoAutomations, automation => automation.Value == 100);
        Assert.Empty(warnings);
        AssertEveryBarIsFull(score);
    }

    /// <summary>The start and the written length of each beat with notes in bar 1, in alphaTab ticks (960 to a quarter).</summary>
    private static List<(double Start, double Length)> WrittenNotes(byte[] midi)
    {
        var score = SavedAndReloaded(midi, []);
        AssertEveryBarIsFull(score);
        return [.. PlayedBeats(score, bar: 0).Select(beat => (beat.PlaybackStart, beat.PlaybackDuration))];
    }

    [Fact]
    public void Import_PalmMutedSixteenths_AreWrittenAsSixteenths_AndSoundAsInTheFile()
    {
        // A palm mute as the app writes it at 84 beats per minute: 80 ms, which is 56 ticks.
        var midi = PianoMidi((0, 56, 40), (120, 176, 40), (600, 656, 40));

        Assert.Equal([(0.0, 240.0), (240, 240), (1200, 240)], WrittenNotes(midi));
        var score = MidiImporter.ToScore(midi, []);
        Assert.All(PlayedBeats(score, bar: 0), beat => Assert.Equal(112, GuitarProWizard.Core.Editing.NotePerformances.Get(beat.Notes[0])?.LengthTicks));
    }

    [Fact]
    public void Import_PalmMutedEighths_AreWrittenAsEighths()
    {
        var midi = PianoMidi((0, 101, 40), (240, 341, 40), (480, 581, 40), (720, 821, 40));

        Assert.Equal([(0.0, 480.0), (480, 480), (960, 480), (1440, 480)], WrittenNotes(midi));
    }

    [Fact]
    public void Import_QuartersThatSoundForNinetyPercent_AreQuarters()
    {
        var midi = PianoMidi((0, 432, 60), (480, 912, 62), (960, 1392, 64), (1440, 1872, 65));

        Assert.Equal([(0.0, 960.0), (960, 960), (1920, 960), (2880, 960)], WrittenNotes(midi));
    }

    [Fact]
    public void Import_AShortNoteBeforeALongPause_EndsAtTheNextEighthLine()
    {
        var midi = PianoMidi((0, 50, 60), (1440, 1920, 62));

        Assert.Equal([(0.0, 480.0), (2880, 960)], WrittenNotes(midi));
    }

    [Fact]
    public void Import_ShortNotesInATripletBeat_AreWrittenAsEighthTriplets()
    {
        var midi = PianoMidi((0, 60, 60), (160, 220, 62), (320, 380, 64));

        Assert.Equal([(0.0, 320.0), (320, 320), (640, 320)], WrittenNotes(midi));
    }

    [Theory]
    [InlineData(120, 240)] // a 16th
    [InlineData(60, 120)] // a 32nd
    [InlineData(180, 360)] // a dotted 16th
    [InlineData(480, 960)] // a quarter held for its whole length
    [InlineData(720, 1440)] // a dotted quarter
    public void Import_ANoteThatSoundsForARealValue_KeepsItBeforeARest(int sounding, double written)
    {
        var midi = PianoMidi((0, sounding, 60), (960, 1440, 62));

        Assert.Equal([(0.0, written), (1920, 960)], WrittenNotes(midi));
    }

    [Fact]
    public void Import_SixteenthTripletsThatSoundFull_KeepTheirRests()
    {
        var midi = PianoMidi((0, 80, 60), (160, 240, 62), (320, 400, 64));

        Assert.Equal([(0.0, 160.0), (320, 160), (640, 160)], WrittenNotes(midi));
    }

    [Fact]
    public void Import_ASongFromARecording_KeepsTheShortEnds()
    {
        var score = MidiImporter.ToScore(PianoMidi((0, 56, 40), (600, 656, 40)), [], finerPlaces: false);

        Assert.Equal([120.0, 120], PlayedBeats(score, bar: 0).Select(beat => beat.PlaybackDuration));
    }

    [Theory]
    [InlineData(Bar + 1)]
    [InlineData(Bar + 29)]
    public void Import_ALastNoteThatRingsAHairPastTheBarLine_AddsNoBar(long end)
    {
        var score = SavedAndReloaded(PianoMidi((0, Quarter, 60), (1440, end, 62)), []);

        Assert.Single(score.MasterBars);
        Assert.Equal([0.0, 2880], PlayedBeats(score, bar: 0).Select(beat => beat.PlaybackStart));
    }

    [Fact]
    public void Import_ALastNoteThatGoesAGridStepIntoTheNextBar_IsTiedOver()
    {
        var score = SavedAndReloaded(PianoMidi((0, Quarter, 60), (1440, Bar + 60, 62)), []);

        Assert.Equal(2, score.MasterBars.Count);
        Assert.True(Assert.Single(PlayedBeats(score, bar: 1)).Notes[0].IsTieDestination);
    }

    [Fact]
    public void Import_AShortLastHitAHairBeforeTheBarLine_IsWrittenInTheNextBar()
    {
        var drums = NoteChunk("Drums", channel: 9, program: 0, (0, 100, 36), (3835, 3839, 38));
        byte[] midi = BytesOf(new MidiFile(drums) { TimeDivision = new TicksPerQuarterNoteTimeDivision(960) });

        var score = SavedAndReloaded(midi, []);

        Assert.Equal(2, score.MasterBars.Count);
        Assert.Equal(2, TrackSongs.Notes(score.Tracks[0]).Count());
        Assert.Equal(0, Assert.Single(PlayedBeats(score, bar: 1)).PlaybackStart);
    }

    [Theory]
    [InlineData(new long[] { 0, 1800 })] // on the last sixteenth
    [InlineData(new long[] { 0, 1440, 1600, 1760 })] // on the last eighth of a triplet
    public void Import_ADrumHitAtTheEndOfABar_AddsNoBar(long[] starts)
    {
        var drums = NoteChunk("Drums", channel: 9, program: 0, [.. starts.Select(start => (start, start + 40, 36))]);

        var score = SavedAndReloaded(BytesOf(new MidiFile(drums) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) }), []);

        Assert.Single(score.MasterBars);
    }

    [Fact]
    public void Import_AChordOfSixtyNotes_NamesTheNotesLeftOut()
    {
        var guitar = NoteChunk("Guitar", channel: 0, program: 30, [.. Enumerable.Range(29, 60).Select(pitch => (0L, (long)Quarter, pitch))]);
        var warnings = new List<string>();

        _ = SavedAndReloaded(BytesOf(new MidiFile(guitar) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) }), warnings);

        // 52 notes are left out of the eight strings: only the highest is above the last fret.
        Assert.Contains("Distortion Guitar, channel 1: 51 notes had no free string in their chord and were left out of bar 1.", warnings);
        Assert.Contains("Distortion Guitar, channel 1: 1 note could not be written (outside 8 strings and 24 frets) and was left out of bar 1.", warnings);
    }

    private static byte[] PianoMidi(params (long Start, long End, int Pitch)[] notes)
    {
        var piano = NoteChunk("Piano", channel: 0, program: 0, notes);
        return BytesOf(new MidiFile(piano) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) });
    }

    private static List<Beat> PlayedBeats(Score score, int bar) =>
        [.. score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.Where(beat => !beat.IsRest)];

    [Theory]
    [InlineData(0x0FFFFFFF, 96)]
    [InlineData(Quarter, 0)]
    public void Import_RefusesASongThatWouldNeverEnd(long noteEnd, int ticksPerQuarter)
    {
        // One note lasting days, or a file whose beat is 0 ticks long, would make millions of bars.
        var guitar = NoteChunk("Guitar", channel: 0, program: 30, (0, noteEnd, 40));
        var file = new MidiFile(guitar) { TimeDivision = new TicksPerQuarterNoteTimeDivision(96) };
        byte[] bytes = BytesOf(file);
        // The beat length is the last two bytes of the 14-byte header.
        bytes[12] = (byte)(ticksPerQuarter >> 8);
        bytes[13] = (byte)ticksPerQuarter;

        var error = Assert.Throws<InvalidDataException>(() => MidiImporter.ToScore(bytes, []));
        Assert.Contains("MIDI file", error.Message);
    }

    private static List<Automation> TempoMarks(params (long Tick, int MicrosecondsPerQuarter)[] tempos)
    {
        var conductor = MidiTestFiles.Chunk(tempos.Select(tempo => (tempo.Tick, (MidiEvent)new SetTempoEvent(tempo.MicrosecondsPerQuarter))));
        var notes = MidiTestFiles.Chunk(Enumerable.Range(0, 24).SelectMany(beat => MidiTestFiles.NoteEvents(beat * Quarter, (beat + 1) * Quarter, 60)));
        var score = MidiImporter.ToScore(MidiTestFiles.BytesOf(conductor, notes), []);
        return [.. score.MasterBars.SelectMany(bar => bar.TempoAutomations.OrderBy(mark => mark.RatioPosition))];
    }

    private static int Microseconds(double beatsPerMinute) => (int)Math.Round(60_000_000 / beatsPerMinute);

    [Theory]
    [InlineData(122.6)]
    [InlineData(120)]
    public void Import_KeepsTheDecimalsOfATempo(double beatsPerMinute)
    {
        var marks = TempoMarks((0, Microseconds(beatsPerMinute)), (Bar, Microseconds(beatsPerMinute + 10)));

        Assert.Equal([beatsPerMinute, Math.Round(beatsPerMinute + 10, 2)], marks.Select(mark => mark.Value));
    }

    [Fact]
    public void Import_ATempoThatBreathesALittle_KeepsItsNumbersAndShowsOneMark()
    {
        double[] tempos = [120, 120.3, 119.8, 120.2, 120.1, 119.7, 120.4, 120];

        var marks = TempoMarks([.. tempos.Select((tempo, beat) => ((long)beat * Quarter, Microseconds(tempo)))]);

        Assert.Equal(tempos, marks.Select(mark => mark.Value));
        Assert.Equal(120, Assert.Single(marks, mark => mark.IsVisible).Value);
    }

    [Fact]
    public void Import_LargeTempoChangesInsideABar_AreAllShown()
    {
        var marks = TempoMarks((0, Microseconds(120)), (Quarter, Microseconds(100)), (2 * Quarter, Microseconds(120)));

        Assert.Equal([120, 100, 120], marks.Where(mark => mark.IsVisible).Select(mark => mark.Value));
    }

    [Fact]
    public void Import_ASlowDownInSmallSteps_ShowsAMarkAtEachWholeStep()
    {
        var tempos = Enumerable.Range(0, 21).Select(step => ((long)step * Quarter, Microseconds(120 - (step * 0.5))));

        var marks = TempoMarks([.. tempos]);

        Assert.Equal(21, marks.Count);
        Assert.Equal(Enumerable.Range(0, 11).Select(step => 120.0 - step), marks.Where(mark => mark.IsVisible).Select(mark => mark.Value));
    }

    [Fact]
    public void Import_KeepsATempoChangeInsideABar()
    {
        // 120 BPM, then 60 BPM from the middle of bar 1 (beat 3).
        var conductor = Chunk((0, new SetTempoEvent(500_000)), (2 * Quarter, new SetTempoEvent(1_000_000)));
        var guitar = NoteChunk("Guitar", channel: 0, program: 30, (0, 4 * Quarter, 40), (4 * Quarter, 8 * Quarter, 42));
        var file = new MidiFile(conductor, guitar) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };

        var score = MidiImporter.ToScore(BytesOf(file), []);

        var change = Assert.Single(score.MasterBars[0].TempoAutomations, automation => automation.RatioPosition > 0);
        Assert.Equal((60.0, 0.5), (change.Value, change.RatioPosition));
    }

    [Fact]
    public void Import_ChannelsWithoutAnInstrumentStayApart()
    {
        // One MIDI track, no instrument changes: a bass line on channel 1 and a lead on channel 2.
        var chunk = Chunk(
            (0, new NoteOnEvent((SevenBitNumber)40, (SevenBitNumber)100) { Channel = (FourBitNumber)0 }),
            (Quarter, new NoteOffEvent((SevenBitNumber)40, (SevenBitNumber)0) { Channel = (FourBitNumber)0 }),
            (0, new NoteOnEvent((SevenBitNumber)72, (SevenBitNumber)100) { Channel = (FourBitNumber)1 }),
            (Quarter, new NoteOffEvent((SevenBitNumber)72, (SevenBitNumber)0) { Channel = (FourBitNumber)1 }));
        var file = new MidiFile(chunk) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };

        var score = MidiImporter.ToScore(BytesOf(file), []);

        Assert.Equal(2, score.Tracks.Count);
    }

    [Fact]
    public void Import_NotesBelowC0_AreLeftOutWithOneWarning_AlsoABlackKey()
    {
        var warnings = new List<string>();

        var score = SavedAndReloaded(NamedNotes("Lead", 0, 0, 1, 60), warnings);

        Assert.Equal([60], TrackSongs.SortedPitches(score.Tracks[0]));
        Assert.Equal(
            "Lead: 2 notes below C0 were left out of bar 1. No instrument plays there; sound libraries use these keys as switches.",
            Assert.Single(warnings, warning => warning.Contains("below C0", StringComparison.Ordinal)));
    }

    [Fact]
    public void Import_NotesBelowC0OnAGuitar_DoNotChangeItsTuning_AndTheHighestAndLowestNotesStay()
    {
        var guitar = NoteChunk("Guitar", channel: 0, program: 27, (0, Quarter, 6), (Quarter, 2 * Quarter, 40));
        var piano = NoteChunk("Piano", channel: 1, program: 0, (0, Quarter, 12), (Quarter, 2 * Quarter, 127));
        var file = new MidiFile(guitar, piano) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };

        var score = SavedAndReloaded(BytesOf(file), []);

        Assert.Equal([64, 59, 55, 50, 45, 40], score.Tracks[0].Staves[0].Tuning.Select(pitch => (int)pitch));
        Assert.Equal([40], TrackSongs.SortedPitches(score.Tracks[0]));
        Assert.Equal([12, 127], TrackSongs.SortedPitches(score.Tracks[1]));
    }

    [Fact]
    public void Import_ADrumPartKeepsItsOwnRuleForLowNotes()
    {
        var warnings = new List<string>();

        _ = SavedAndReloaded(NamedNotes("Kit", 9, 4, 36), warnings);

        Assert.Contains("Kit: 1 note could not be written (drum sounds the program does not know) and was left out of bar 1.", warnings);
        Assert.DoesNotContain(warnings, warning => warning.Contains("below C0", StringComparison.Ordinal));
    }

    [Fact]
    public void Import_APartWithOnlyNotesBelowC0_IsLeftOutAsAWhole()
    {
        var switches = NoteChunk("Switches", channel: 0, program: 27, (0, Quarter, 0));
        var piano = NoteChunk("Piano", channel: 1, program: 0, (0, Quarter, 60));
        var file = new MidiFile(switches, piano) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };
        var warnings = new List<string>();

        var score = SavedAndReloaded(BytesOf(file), warnings);

        Assert.Equal("Piano", Assert.Single(score.Tracks).Name);
        Assert.Single(warnings, warning => warning.StartsWith("Switches: 1 note below C0 ", StringComparison.Ordinal));
    }

    [Fact]
    public void Import_AFileWithOnlyNotesBelowC0_SaysSo()
    {
        var error = Assert.Throws<InvalidDataException>(() => MidiImporter.ToScore(NamedNotes("Switches", 0, 0), []));

        Assert.Equal("This MIDI file has only notes below C0, where no instrument plays.", error.Message);
    }

    [Fact]
    public void Import_TracksWithoutAnInstrument_GetItFromTheirNames()
    {
        var guitar = NamedChunk("Guitar", 0, 52);
        var bass = NamedChunk("Bass", 1, 33);
        var drums = NamedChunk("Drums", 2, 36);
        var file = new MidiFile(guitar, bass, drums) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };
        var warnings = new List<string>();

        var score = SavedAndReloaded(BytesOf(file), warnings);

        Assert.Equal(6, score.Tracks[0].Staves[0].Tuning.Count);
        Assert.Equal(4, score.Tracks[1].Staves[0].Tuning.Count);
        Assert.True(score.Tracks[2].IsPercussion);
        Assert.DoesNotContain(warnings, warning => warning.StartsWith("The file does not say", StringComparison.Ordinal));
    }

    [Fact]
    public void Import_ABassDrumTrackWithoutAnInstrument_IsADrumPart()
    {
        var score = SavedAndReloaded(NamedNotes("Bass Drum", 0, 36), []);

        Assert.True(score.Tracks[0].IsPercussion);
    }

    [Theory]
    [InlineData("Bass Clarinet")]
    [InlineData("Bass Voice")]
    [InlineData("Track 1")]
    [InlineData("Steel Drum")]
    public void Import_ATrackWhoseNameDecidesNothing_StaysAPiano_AndIsNamedInAWarning(string name)
    {
        var warnings = new List<string>();

        var score = SavedAndReloaded(NamedNotes(name, 0, 48), warnings);

        Assert.Empty(score.Tracks[0].Staves[0].Tuning);
        Assert.False(score.Tracks[0].IsPercussion);
        Assert.Equal($"The file does not say which instrument {name} is, so it is written as piano notes without a tab.", Assert.Single(warnings));
    }

    [Fact]
    public void Import_SeveralTracksWithoutAnInstrument_AreNamedInOneWarning()
    {
        var file = new MidiFile(NamedChunk("Track 1", 0, 48), NamedChunk("Track 2", 1, 50)) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };
        var warnings = new List<string>();

        _ = SavedAndReloaded(BytesOf(file), warnings);

        Assert.Equal("The file does not say which instrument Track 1 and Track 2 are, so they are written as piano notes without a tab.", Assert.Single(warnings));
    }

    [Fact]
    public void Import_ATrackNamedBassWithAPianoSound_StaysAPiano()
    {
        var file = new MidiFile(NoteChunk("Bass", channel: 0, program: 0, (0, Quarter, 33))) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };

        var score = SavedAndReloaded(BytesOf(file), []);

        Assert.Empty(score.Tracks[0].Staves[0].Tuning);
    }

    /// <summary>A track with a name and no instrument, its notes one quarter note after the other.</summary>
    private static TrackChunk NamedChunk(string name, int channel, params int[] pitches)
    {
        var events = new List<(long Tick, MidiEvent Event)> { (0, new SequenceTrackNameEvent(name)) };
        for (int index = 0; index < pitches.Length; index++)
        {
            events.AddRange(MidiTestFiles.NoteEvents(index * Quarter, (index + 1) * Quarter, pitches[index], channel));
        }

        return Chunk([.. events]);
    }

    private static byte[] NamedNotes(string name, int channel, params int[] pitches) =>
        // One track is written as one track, or the name would go to a track of its own.
        MidiTestFiles.BytesOf(NamedChunk(name, channel, pitches));

    [Fact]
    public void IsMidi_LooksAtTheFileStartNotTheName()
    {
        Assert.True(MidiImporter.IsMidi(BandMidi()));
        Assert.False(MidiImporter.IsMidi("PK"u8.ToArray()));
    }

    /// <summary>One MIDI track with a guitar sound on each of the channels (counted from 0), each playing its pitch for one quarter at its start.</summary>
    private static List<(long Tick, MidiEvent Event)> Guitars(params (int Channel, int Pitch, long Start)[] notes)
    {
        var events = notes.Select(note => note.Channel).Distinct().Select(channel => MidiTestFiles.ProgramAt(0, 30, channel)).ToList();
        foreach (var (channel, pitch, start) in notes)
        {
            events.AddRange(MidiTestFiles.NoteEvents(start, start + Quarter, pitch, channel));
        }

        return events;
    }

    private static List<string> PartsOf(byte[] midi) =>
        [.. MidiFileReader.Read(midi).Parts.Select(part => $"{part.Name}: {string.Join(" ", part.Notes.Select(note => note.Pitch).Order())}")];

    private static byte[] OneTrack(List<(long Tick, MidiEvent Event)> events) => MidiTestFiles.BytesOf(MidiTestFiles.Chunk(events));

    [Theory]
    [InlineData(0, 2)]
    [InlineData(0, 1)]
    public void Import_OneTrackFile_KeepsTwoGuitarsApart(int first, int second)
    {
        byte[] midi = OneTrack(Guitars((first, 52, 0), (second, 52, 0), (second, 55, Quarter)));

        var parts = PartsOf(midi);

        Assert.Equal([$"Distortion Guitar, channel {first + 1}: 52", $"Distortion Guitar, channel {second + 1}: 52 55"], parts);
    }

    [Fact]
    public void Import_OneTrackFile_KeepsFourGuitarChannelsApartWhenOnePlaysChords()
    {
        byte[] midi = OneTrack(Guitars((0, 40, 0), (1, 45, 0), (2, 50, 0), (3, 55, 0), (3, 59, 0)));

        Assert.Equal(4, PartsOf(midi).Count);
    }

    [Theory]
    [InlineData(0, 1, 2, 3, 4, 5)]
    [InlineData(6, 7, 8, 10, 11, 12)]
    public void Import_OneTrackFile_JoinsOneChannelForEachString(int first, int second, int third, int fourth, int fifth, int sixth)
    {
        int[] channels = [first, second, third, fourth, fifth, sixth];
        byte[] midi = OneTrack(Guitars([.. channels.Select((channel, index) => (channel, 40 + index, (long)index * Quarter))]));

        Assert.Equal([$"Distortion Guitar, channel {first + 1}: 40 41 42 43 44 45"], PartsOf(midi));
    }

    [Fact]
    public void Import_OneTrackFile_TheBendChannelAfterTheDrumChannelIsTheNextOne()
    {
        var events = Guitars((8, 52, 0), (10, 55, Quarter));
        events.Add(MidiTestFiles.Wheel(Quarter + 10, 2000, channel: 10));

        Assert.Equal(["Distortion Guitar, channel 9: 52 55"], PartsOf(OneTrack(events)));
    }

    [Fact]
    public void Import_AFileWithATrackForEachGuitar_GroupsItsChannelsAsBefore()
    {
        var chunks = Enumerable.Range(0, 6).Select(channel => MidiTestFiles.Chunk(Guitars((channel, 40 + channel, 0)))).ToArray();

        var parts = MidiFileReader.Read(MidiTestFiles.BytesOf(chunks)).Parts;

        Assert.Equal(6, parts.Count);
    }

    [Fact]
    public void Import_AOneTrackFileWithAnUnknownFormatNumber_IsStillRead()
    {
        const int FormatByte = 9;
        byte[] midi = OneTrack(Guitars((0, 52, 0)));
        midi[FormatByte] = 7;

        Assert.Equal(["Distortion Guitar, channel 1: 52"], PartsOf(midi));
    }

    /// <summary>A guitar track on one channel: the given events and a quarter note at each of the given beats.</summary>
    private static TrackChunk MixedTrack(int channel, IEnumerable<(long Tick, MidiEvent Event)> events, int notes = 4) => MidiTestFiles.Chunk(
    [
        MidiTestFiles.ProgramAt(0, 27, channel),
        .. events,
        .. Enumerable.Range(0, notes).SelectMany(beat => MidiTestFiles.NoteEvents((long)beat * Quarter, (long)(beat + 1) * Quarter, 52 + channel, channel)),
    ]);

    private static (long Tick, MidiEvent Event)[] Mix(int volume, int pan, int channel = 0, long tick = 0) =>
        [MidiTestFiles.Control(tick, 7, volume, channel), MidiTestFiles.Control(tick, 10, pan, channel)];

    private static List<(int Volume, int Pan)> Levels(Score score) =>
        score.Tracks.Select(track => ((int)track.PlaybackInfo.Volume, (int)track.PlaybackInfo.Balance)).ToList();

    /// <summary>The values of the volume and pan controllers of a MIDI file, by channel.</summary>
    private static List<(int Channel, int Controller, int Value)> Controllers(byte[] midi)
    {
        using var stream = new MemoryStream(midi);
        return MidiFile.Read(stream).GetTrackChunks()
            .SelectMany(chunk => chunk.Events.OfType<ControlChangeEvent>())
            .Where(change => change.ControlNumber == 7 || change.ControlNumber == 10)
            .Select(change => ((int)change.Channel, (int)change.ControlNumber, (int)change.ControlValue))
            .Distinct()
            .Order()
            .ToList();
    }

    [Fact]
    public void Import_TakesVolumeAndPanOfEachTrack_InSeventeenSteps()
    {
        byte[] midi = MidiTestFiles.BytesOf(MixedTrack(0, Mix(40, 96)), MixedTrack(1, Mix(80, 0, 1)));

        var score = SavedAndReloaded(midi, []);

        Assert.Equal([(5, 12), (10, 0)], Levels(score));
    }

    [Fact]
    public void Import_ATrackWithoutVolume_CountsAsTheStartVolumeOnlyWhenAnotherSetsOne()
    {
        var without = MidiImporter.ToScore(MidiTestFiles.BytesOf(MixedTrack(0, []), MixedTrack(1, [])), []);
        var one = MidiImporter.ToScore(MidiTestFiles.BytesOf(MixedTrack(0, [MidiTestFiles.Control(0, 7, 80)]), MixedTrack(1, [])), []);

        Assert.Equal([(15, 8), (15, 8)], Levels(without));
        Assert.Equal([(10, 8), (13, 8)], Levels(one));
    }

    [Fact]
    public void Import_CountsAControllerOfAnotherTrack_ForEveryTrackOfTheChannel()
    {
        var controls = MidiTestFiles.Chunk(Mix(40, 96));

        var score = MidiImporter.ToScore(MidiTestFiles.BytesOf(controls, MixedTrack(0, []), MixedTrack(0, [])), []);

        Assert.Equal([(5, 12), (5, 12)], Levels(score));
    }

    [Fact]
    public void Import_TakesTheVolumeOfMostNotes_NotOfAFadeInOrALaterChange()
    {
        var fade = MixedTrack(0, [MidiTestFiles.Control(0, 7, 0), MidiTestFiles.Control(Quarter, 7, 50), MidiTestFiles.Control(2 * Quarter, 7, 100)], notes: 20);
        var later = MixedTrack(1, [MidiTestFiles.Control(0, 7, 40, 1), MidiTestFiles.Control(3 * Quarter, 7, 120, 1)]);

        var score = MidiImporter.ToScore(MidiTestFiles.BytesOf(fade, later), []);

        Assert.Equal([13, 5], Levels(score).Select(level => level.Volume));
    }

    [Fact]
    public void Import_TheLowestAndHighestValues_AreSavedBackAsAMidiFileCanHoldThem()
    {
        byte[] midi = MidiTestFiles.BytesOf(MixedTrack(0, Mix(0, 127)), MixedTrack(1, Mix(127, 0, 1)));

        var score = SavedAndReloaded(midi, []);
        // The writer puts each track on two channels; sorted by controller, the volume (7) comes before the pan (10).
        var saved = Controllers(GuitarProWizard.Core.Export.MidiWriter.ToBytes(score))
            .GroupBy(controller => controller.Channel)
            .Select(channel => (Volume: channel.First().Value, Pan: channel.Last().Value))
            .Distinct();

        Assert.Equal([(0, 16), (16, 0)], Levels(score));
        Assert.Equal([(0, 127), (127, 0)], saved);
    }

    [Fact]
    public void Import_SavedAsMidiAndOpenedAgain_HasTheSameVolumesAndPans()
    {
        byte[] midi = MidiTestFiles.BytesOf(MixedTrack(0, Mix(40, 96)), MixedTrack(1, Mix(80, 32, 1)), MixedTrack(2, Mix(104, 64, 2)));

        byte[] first = GuitarProWizard.Core.Export.MidiWriter.ToBytes(MidiImporter.ToScore(midi, []));
        byte[] second = GuitarProWizard.Core.Export.MidiWriter.ToBytes(MidiImporter.ToScore(first, []));

        var score = MidiImporter.ToScore(second, []);
        Assert.Equal([(5, 12), (10, 4), (13, 8)], Levels(score));
        Assert.Equal(Controllers(first), Controllers(second));
    }

    private static byte[] BytesOf(MidiFile file)
    {
        using var stream = new MemoryStream();
        file.Write(stream);
        return stream.ToArray();
    }

    /// <summary>Converts the MIDI file, saves it as Guitar Pro and loads it again, proving the result is a valid song.</summary>
    private static Score SavedAndReloaded(byte[] midi, List<string> warnings) =>
        ScoreReader.Load(GuitarProWriter.ToBytes(MidiImporter.ToScore(midi, warnings)));
    /// <summary>Each voice that has notes must add up to exactly one bar, or Guitar Pro would show broken bars.</summary>
    private static void AssertEveryBarIsFull(Score score)
    {
        foreach (var bar in score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars))
        {
            double barLength = bar.MasterBar.CalculateDuration();
            foreach (var voice in bar.Voices.Where(voice => !voice.IsEmpty))
            {
                Assert.Equal(barLength, voice.Beats.Sum(beat => beat.PlaybackDuration));
            }
        }
    }

    /// <summary>
    /// Conductor track (title, tempo 100 then 140 in bar 2, 3/4 from bar 3); guitar with a chord, a note held over a bar
    /// line, a dotted note and an overlapping high note; bass; drums with one sound alphaTab does not know; piano.
    /// </summary>
    private static byte[] BandMidi()
    {
        var conductor = Chunk(
            (0, new SequenceTrackNameEvent("My Song")),
            (0, new SetTempoEvent(600_000)),
            (Bar, new SetTempoEvent(428_571)),
            (2 * Bar, new TimeSignatureEvent(3, 4)));
        var guitar = NoteChunk("Guitar", channel: 0, program: 30,
            (0, Quarter, 40), (0, 2 * Quarter, 64), (Quarter, 2 * Quarter, 40), (Quarter, 2 * Quarter, 47), (Quarter, 2 * Quarter, 52),
            (3 * Quarter, 5 * Quarter, 43), (2 * Bar, 2 * Bar + 3 * Quarter / 2, 45), (2 * Bar + 3 * Quarter / 2, 2 * Bar + 2 * Quarter, 45));
        var bass = NoteChunk("Bass", channel: 1, program: 33, (0, 2 * Quarter, 28));
        var drums = NoteChunk("Drums", channel: 9, program: 0, (0, 60, 36), (0, 60, 42), (Quarter, Quarter + 60, 38), (Quarter, Quarter + 60, 42), (2 * Quarter, 2 * Quarter + 60, 27));
        var piano = NoteChunk("Piano", channel: 2, program: 0, (0, Quarter, 60));
        var file = new MidiFile(conductor, guitar, bass, drums, piano) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };
        return BytesOf(file);
    }

    private static TrackChunk NoteChunk(string name, int channel, int program, params (long Start, long End, int Pitch)[] notes)
    {
        var events = new List<(long Tick, MidiEvent Event)>
        {
            (0, new SequenceTrackNameEvent(name)),
            (0, new ProgramChangeEvent((SevenBitNumber)program) { Channel = (FourBitNumber)channel }),
        };
        foreach (var note in notes)
        {
            events.Add((note.Start, new NoteOnEvent((SevenBitNumber)note.Pitch, (SevenBitNumber)100) { Channel = (FourBitNumber)channel }));
            events.Add((note.End, new NoteOffEvent((SevenBitNumber)note.Pitch, (SevenBitNumber)0) { Channel = (FourBitNumber)channel }));
        }

        return Chunk([.. events]);
    }

    /// <summary>MIDI stores the time since the previous event, so absolute ticks are turned into gaps.</summary>
    private static TrackChunk Chunk(params (long Tick, MidiEvent Event)[] events)
    {
        var chunk = new TrackChunk();
        long previous = 0;
        foreach (var (tick, midiEvent) in events.OrderBy(item => item.Tick))
        {
            midiEvent.DeltaTime = tick - previous;
            chunk.Events.Add(midiEvent);
            previous = tick;
        }

        return chunk;
    }

    private static List<Note> GuitarNotes(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)];

    private static byte[] GuitarMidi(params (long Start, long End, int Pitch)[] notes) =>
        BytesOf(new MidiFile(NoteChunk("Guitar", channel: 0, program: 27, notes)) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) });

    /// <summary>Start, pitch and length of every note of a MIDI file, in quarters.</summary>
    private static List<(double Start, int Pitch, double Length)> Sounded(byte[] midi)
    {
        var file = MidiFile.Read(new MemoryStream(midi));
        double quarter = ((TicksPerQuarterNoteTimeDivision)file.TimeDivision).TicksPerQuarterNote;
        return [.. file.GetNotes().Select(note => (note.Time / quarter, (int)note.NoteNumber, note.Length / quarter)).Order()];
    }

    [Fact]
    public void Import_ASongOfOneBarWithOverlappingNotes_StaysOneBar()
    {
        var score = MidiImporter.ToScore(GuitarMidi((0, Bar, 48), (Quarter * 2, Bar, 74)), []);

        var bar = Assert.Single(score.Tracks[0].Staves[0].Bars);
        Assert.Equal(2, bar.Voices.Count);
        Assert.Equal([0.0, 1920], GuitarNotes(score).Select(note => note.Beat.AbsolutePlaybackStart).Order());
    }

    [Fact]
    public void Import_ANoteThatNeedsAHeldString_EndsOnlyTheRingingNoteThere()
    {
        // A C chord that rings for the whole bar, then D5, which only the two highest strings hold.
        byte[] midi = GuitarMidi((0, Bar, 48), (0, Bar, 55), (0, Bar, 60), (0, Bar, 64), (0, Bar, 67), (0, Bar, 72), (Quarter * 2, Bar, 74));
        var warnings = new List<string>();

        var score = MidiImporter.ToScore(midi, warnings);

        var notes = GuitarNotes(score);
        var added = Assert.Single(notes, note => (int)note.RealValue == 74);
        Assert.Equal(score.Tracks[0].Staves[0].Tuning.Count, (int)added.String);
        var cut = Assert.Single(notes, note => (int)note.RealValue == 72);
        Assert.Equal((int)added.String, (int)cut.String);
        Assert.Equal(1920, cut.Beat.PlaybackDuration);
        var held = notes.Where(note => note.IsTieDestination).ToList();
        Assert.Equal([48, 55, 60, 64, 67], held.Select(note => (int)note.RealValue).Order());
        Assert.All(held, note => Assert.Equal((int)note.TieOrigin!.String, (int)note.String));
        Assert.All(held, note => Assert.Equal(1920, note.Beat.PlaybackStart));
        Assert.All(held, note => Assert.Equal(1920, note.Beat.PlaybackDuration));
        Assert.DoesNotContain(warnings, warning => warning.Contains("on top of each other", StringComparison.Ordinal));
        Assert.Equal(Sounded(midi), Sounded(GuitarProWizard.Core.Export.MidiWriter.ToBytes(score)));
    }

    [Fact]
    public void Import_ASingleRingingNote_EndsWhereANewNoteTakesItsString()
    {
        // E2 and F2 are both on the lowest string only.
        var score = MidiImporter.ToScore(GuitarMidi((0, Bar, 40), (Quarter * 2, Bar, 41)), []);

        var notes = GuitarNotes(score);
        Assert.DoesNotContain(notes, note => note.IsTieDestination);
        Assert.Equal([1920.0, 1920], notes.Select(note => note.Beat.PlaybackDuration));
    }

    [Fact]
    public void Import_ANoteHeldUnderAnother_KeepsItsLength_OnAStringOfItsOwn()
    {
        var score = MidiImporter.ToScore(GuitarMidi((0, Quarter * 2, 55), (Quarter / 2, Quarter * 2, 64)), []);

        var notes = GuitarNotes(score).Where(note => !note.IsTieDestination).ToList();
        Assert.Equal(2, notes.Select(note => note.String).Distinct().Count());
        Assert.Equal(1920, notes[0].Beat.PlaybackDuration);
    }

    [Fact]
    public void Import_APickedChordThatRings_HasAStringForEachNote()
    {
        var score = MidiImporter.ToScore(GuitarMidi((0, Bar, 48), (Quarter, Bar, 55), (Quarter * 2, Bar, 60), (Quarter * 3, Bar, 64)), []);

        var notes = GuitarNotes(score).Where(note => !note.IsTieDestination).ToList();
        Assert.Equal(4, notes.Select(note => note.String).Distinct().Count());
    }

    [Fact]
    public void Import_AChordReleasedNoteByNote_HasSixStrings()
    {
        var score = MidiImporter.ToScore(GuitarMidi((0, Quarter, 48), (0, Quarter, 55), (0, Quarter * 2, 60), (0, Quarter * 2, 64),
            (0, Bar, 67), (0, Bar, 72)), []);

        var notes = GuitarNotes(score).Where(note => !note.IsTieDestination).ToList();
        Assert.Equal(6, notes.Select(note => note.String).Distinct().Count());
    }

    [Fact]
    public void Import_ARunOfNotesThatOverlapALittle_KeepsItsPitches_WithOneNotePerString()
    {
        int[] pitches = [48, 50, 52, 53, 55, 57, 59, 60];
        const int Eighth = Quarter / 2;
        var played = pitches.Select((pitch, index) => ((long)(index * Eighth), (long)(((index + 1) * Eighth) + (Quarter / 8)), pitch)).ToArray();

        var score = MidiImporter.ToScore(GuitarMidi(played), []);

        var notes = GuitarNotes(score);
        Assert.Equal(pitches, notes.Where(note => !note.IsTieDestination).OrderBy(note => note.Beat.AbsolutePlaybackStart).Select(note => (int)note.RealValue));
        Assert.DoesNotContain(notes, first => notes.Any(second => first != second && first.String == second.String
            && first.Beat.AbsolutePlaybackStart <= second.Beat.AbsolutePlaybackStart
            && second.Beat.AbsolutePlaybackStart < first.Beat.AbsolutePlaybackStart + first.Beat.PlaybackDuration));
    }

    // Two notes that start together and end apart are two voices: E4 and G4 would both take the highest string.
    [Theory]
    [InlineData(64, 67)]
    [InlineData(40, 41)] // only the lowest string holds either, and no note is left out for that
    public void Import_PlansTheStringsOfVoicesThatStartTogether(int longNote, int shortNote)
    {
        byte[] midi = MidiTestFiles.BytesOf(MidiTestFiles.Chunk(
            [MidiTestFiles.ProgramAt(0, 27), .. MidiTestFiles.NoteEvents(0, Quarter * 2, longNote), .. MidiTestFiles.NoteEvents(0, Quarter, shortNote)]));

        var score = MidiImporter.ToScore(midi, []);

        var notes = TrackSongs.Notes(score.Tracks[0]).Where(note => !note.IsTieDestination).ToList();
        Assert.Equal(new[] { longNote, shortNote }.Order(), notes.Select(note => (int)note.RealValue).Order());
        bool onlyOneStringHoldsThem = shortNote < 45;
        Assert.Equal(onlyOneStringHoldsThem ? 1 : 2, notes.Select(note => note.String).Distinct().Count());
    }


    // Without the single track format the library would give one chunk a track of its own for the names and tempos.
    private static byte[] SongOfTracks(params TrackChunk[] chunks)
    {
        var file = new MidiFile(chunks) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };
        using var stream = new MemoryStream();
        file.Write(stream, chunks.Length == 1 ? MidiFileFormat.SingleTrack : MidiFileFormat.MultiTrack);
        return stream.ToArray();
    }

    // The stated length of a track stands in the four bytes behind "MTrk", high byte first.
    private static byte[] WithTrackLength(byte[] file, int track, Func<int, int> change)
    {
        byte[] changed = [.. file];
        int head = 0;
        for (int found = 0; found <= track; found++)
        {
            head += 1 + changed.AsSpan(head + 1).IndexOf("MTrk"u8);
        }

        var length = changed.AsSpan(head + 4, 4);
        BinaryPrimitives.WriteInt32BigEndian(length, change(BinaryPrimitives.ReadInt32BigEndian(length)));
        return changed;
    }

    private static void AssertAllNotesAndNoWarning(byte[] whole, byte[] broken)
    {
        var warnings = new List<string>();

        var song = MidiFileReader.Read(broken, warnings);

        Assert.Equal(MidiFileReader.Read(whole).Parts.Select(part => part.Notes.Count), song.Parts.Select(part => part.Notes.Count));
        Assert.DoesNotContain(warnings, warning => warning.Contains("ends early", StringComparison.Ordinal));
        Assert.False(MidiFileReader.EndsEarly(broken));
    }

    private static TrackChunk LongTrack(string name, int channel, int program, int notes) =>
        NoteChunk(name, channel, program, [.. Enumerable.Range(0, notes).Select(index => ((long)index * Quarter, ((long)index * Quarter) + 100, 40))]);

    [Theory]
    [InlineData(1, 0, false)]
    [InlineData(1, 0, true)]
    [InlineData(2, 0, false)]
    [InlineData(2, 1, false)]
    [InlineData(2, 0, true)]
    [InlineData(2, 1, true)]
    public void Import_TrackLengthStatedTooShort_KeepsEveryNote(int tracks, int shortTrack, bool isZero)
    {
        TrackChunk[] both = [LongTrack("Guitar", 0, 30, 40), LongTrack("Bass", 1, 33, 40)];
        byte[] whole = SongOfTracks(both[..tracks]);

        byte[] broken = WithTrackLength(whole, shortTrack, length => isZero ? 0 : length / 2);

        AssertAllNotesAndNoWarning(whole, broken);
    }

    [Fact]
    public void Import_TrackLengthWithOnlyItsLowBytes_KeepsEveryNote()
    {
        byte[] whole = SongOfTracks(LongTrack("Guitar", 0, 30, 14000));

        byte[] broken = WithTrackLength(whole, 0, length =>
        {
            Assert.True(length > ushort.MaxValue);
            return length & ushort.MaxValue;
        });

        AssertAllNotesAndNoWarning(whole, broken);
    }
}
