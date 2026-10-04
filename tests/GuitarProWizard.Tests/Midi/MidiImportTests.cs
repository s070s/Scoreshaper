using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.Midi;

public class MidiImportTests
{
    private const int Quarter = 480;
    private const int Bar = Quarter * 4;

    [Fact]
    public void Import_KeepsTracksTuningsTimeSignaturesAndTempo()
    {
        var warnings = new List<string>();

        var score = ScoreReader.Load(MidiImporter.ToGuitarProBytes(BandMidi(), warnings));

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

        var score = ScoreReader.Load(MidiImporter.ToGuitarProBytes(BandMidi(), warnings));

        var guitarStarts = TrackSongs.Notes(score.Tracks[0]).Where(note => !note.IsTieDestination).Select(note => note.RealValue).Order();
        Assert.Equal([40, 40, 43, 45, 45, 47, 52, 64], guitarStarts);
        Assert.Contains(TrackSongs.Notes(score.Tracks[0]), note => note.IsTieDestination && note.RealValue == 43);
        Assert.Equal([36, 38, 42, 42], TrackSongs.SortedPitches(score.Tracks[2]));
        Assert.Contains(warnings, warning => warning.StartsWith("Drums: 1 notes could not be written"));
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void RoundTrip_ThroughTheAppsOwnMidi_KeepsThePitches()
    {
        var original = TrackSongs.GuitarBassDrums();
        byte[] midi = GuitarProWizard.Core.Export.MidiWriter.ToBytes(original);

        var score = ScoreReader.Load(MidiImporter.ToGuitarProBytes(midi, []));

        for (int track = 0; track < original.Tracks.Count; track++)
        {
            Assert.Equal(TrackSongs.SortedPitches(original.Tracks[track]), TrackSongs.SortedPitches(score.Tracks[track]));
        }
    }

    [Fact]
    public async Task Batch_ReadsMidiFilesLikeGuitarProFiles()
    {
        string root = Path.Combine(Path.GetTempPath(), "gpw-midi-" + Guid.NewGuid().ToString("N"));
        string input = Path.Combine(root, "in");
        Directory.CreateDirectory(input);
        File.WriteAllBytes(Path.Combine(input, "band.mid"), BandMidi());
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(root, "out");
        try
        {
            var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

            var band = Assert.Single(result.Files);
            Assert.Equal(FileStatus.Success, band.Status);
            Assert.True(File.Exists(band.Parts[0].Outputs[0]));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Import_SongThatStartsInThreeFour()
    {
        var conductor = Chunk((0, new TimeSignatureEvent(3, 4)), (0, new SetTempoEvent(500_000)));
        var guitar = NoteChunk("Guitar", channel: 0, program: 30, (0, 3 * Quarter, 45), (3 * Quarter, 4 * Quarter, 47));
        var file = new MidiFile(conductor, guitar) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };
        using var stream = new MemoryStream();
        file.Write(stream);

        var score = ScoreReader.Load(MidiImporter.ToGuitarProBytes(stream.ToArray(), []));

        Assert.Equal(2, score.MasterBars.Count);
        Assert.Equal(3, score.MasterBars[0].TimeSignatureNumerator);
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void Import_JoinsChannelsOfTheSameInstrumentAndNamesUnnamedTracks()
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

        var file = new MidiFile(Chunk([.. events])) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };
        using var stream = new MemoryStream();
        // Format 0 keeps all channels in one MIDI track, as many older files do.
        file.Write(stream, MidiFileFormat.SingleTrack);

        var song = MidiFileReader.Read(stream.ToArray());

        Assert.Equal(["Guitars (track 1)", "Bass (track 1)"], song.Parts.Select(part => part.Name));
        Assert.Equal(2, song.Parts[0].Notes.Count);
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
        using var stream = new MemoryStream();
        file.Write(stream);

        var score = ScoreReader.Load(MidiImporter.ToGuitarProBytes(stream.ToArray(), []));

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
        using var stream = new MemoryStream();
        file.Write(stream);

        var score = ScoreReader.Load(MidiImporter.ToGuitarProBytes(stream.ToArray(), []));

        Assert.Equal([36, 38], TrackSongs.SortedPitches(score.Tracks[0]));
        AssertEveryBarIsFull(score);
    }

    [Theory]
    [InlineData(0x0FFFFFFF, 96)]
    [InlineData(Quarter, 0)]
    public void Import_RefusesASongThatWouldNeverEnd(long noteEnd, int ticksPerQuarter)
    {
        // One note lasting days, or a file whose beat is 0 ticks long, would make millions of bars.
        var guitar = NoteChunk("Guitar", channel: 0, program: 30, (0, noteEnd, 40));
        var file = new MidiFile(guitar) { TimeDivision = new TicksPerQuarterNoteTimeDivision(96) };
        using var stream = new MemoryStream();
        file.Write(stream);
        byte[] bytes = stream.ToArray();
        // The beat length is the last two bytes of the 14-byte header.
        bytes[12] = (byte)(ticksPerQuarter >> 8);
        bytes[13] = (byte)ticksPerQuarter;

        var error = Assert.Throws<InvalidDataException>(() => MidiImporter.ToScore(bytes, []));
        Assert.Contains("MIDI file", error.Message);
    }

    [Fact]
    public void Import_KeepsATempoChangeInsideABar()
    {
        // 120 BPM, then 60 BPM from the middle of bar 1 (beat 3).
        var conductor = Chunk((0, new SetTempoEvent(500_000)), (2 * Quarter, new SetTempoEvent(1_000_000)));
        var guitar = NoteChunk("Guitar", channel: 0, program: 30, (0, 4 * Quarter, 40), (4 * Quarter, 8 * Quarter, 42));
        var file = new MidiFile(conductor, guitar) { TimeDivision = new TicksPerQuarterNoteTimeDivision(Quarter) };
        using var stream = new MemoryStream();
        file.Write(stream);

        var score = MidiImporter.ToScore(stream.ToArray(), []);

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
        using var stream = new MemoryStream();
        file.Write(stream);

        var score = MidiImporter.ToScore(stream.ToArray(), []);

        Assert.Equal(2, score.Tracks.Count);
    }

    [Fact]
    public void IsMidi_LooksAtTheFileStartNotTheName()
    {
        Assert.True(MidiImporter.IsMidi(BandMidi()));
        Assert.False(MidiImporter.IsMidi("PK"u8.ToArray()));
    }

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
        using var stream = new MemoryStream();
        file.Write(stream);
        return stream.ToArray();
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
}
