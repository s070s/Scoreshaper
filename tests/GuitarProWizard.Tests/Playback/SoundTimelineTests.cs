using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Playback;
using Melanchall.DryWetMidi.Common;
using Dry = Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.Playback;

public class SoundTimelineTests
{
    private const int TicksPerQuarter = 480;
    private const string Tempos = "\\tempo 120 . :4 1.6 1.6 1.6 1.6 | \\tempo 60 2.6 2.6 2.6 2.6 | r r r r | \\tempo 200 3.6 3.6 3.6 3.6 |";
    private const string TwoTracks = "\\track \"One\" :4 1.6 1.6 1.6 1.6 | \\track \"Two\" :4 2.5 2.5 2.5 2.5 |";

    /// <summary>A MIDI file with a tempo track (120, then 60 from tick 960) and one track of the given events at absolute ticks.</summary>
    private static byte[] Midi(params (long Tick, Dry.MidiEvent Event)[] events)
    {
        var tempo = new Dry.TrackChunk(new Dry.SetTempoEvent(500_000), new Dry.SetTempoEvent(1_000_000) { DeltaTime = 960 });
        var music = new Dry.TrackChunk();
        long previous = 0;
        foreach (var (tick, midiEvent) in events)
        {
            midiEvent.DeltaTime = tick - previous;
            previous = tick;
            music.Events.Add(midiEvent);
        }

        using var stream = new MemoryStream();
        new Dry.MidiFile(tempo, music) { TimeDivision = new Dry.TicksPerQuarterNoteTimeDivision(TicksPerQuarter) }.Write(stream);
        return stream.ToArray();
    }

    private static Dry.NoteOnEvent On(int key, int velocity = 100, int channel = 0) => new((SevenBitNumber)key, (SevenBitNumber)velocity) { Channel = (FourBitNumber)channel };

    private static Dry.NoteOffEvent Off(int key, int channel = 0) => new((SevenBitNumber)key, (SevenBitNumber)0) { Channel = (FourBitNumber)channel };

    private static Dry.ControlChangeEvent Control(int number, int value, int channel = 0) => new((SevenBitNumber)number, (SevenBitNumber)value) { Channel = (FourBitNumber)channel };

    [Fact]
    public void From_GivesEveryMessageItsTimeInMilliseconds_AcrossTempoChanges()
    {
        var timeline = SoundTimeline.From(Midi((0, On(60)), (480, Off(60)), (1440, On(62)), (1920, Off(62))));

        Assert.Equal([0, 500, 2000, 3000], timeline.Events.Select(message => Math.Round(message.Milliseconds, 3)));
        Assert.Equal([true, false, true, false], timeline.Events.Select(message => message.IsNoteOn));
        Assert.Equal(3000, timeline.LengthMilliseconds, 3);
        Assert.Equal(1, timeline.Events[0].Chunk);
        Assert.Equal(0x90 | (60 << 8) | (100 << 16), timeline.Events[0].Packed);
    }

    [Fact]
    public void From_AtTheSameTime_PutsNoteOffsFirst_ThenSettings_ThenNoteOns()
    {
        var timeline = SoundTimeline.From(Midi(
            (0, On(60)), (480, On(60)), (480, Control(7, 90)), (480, Off(60)), (480, new Dry.ProgramChangeEvent((SevenBitNumber)25)), (960, new Dry.NoteOnEvent((SevenBitNumber)60, (SevenBitNumber)0))));

        Assert.Equal(
            [SoundEvent.NoteOnKind, SoundEvent.NoteOffKind, SoundEvent.ControllerKind, SoundEvent.ProgramKind, SoundEvent.NoteOnKind, SoundEvent.NoteOffKind],
            timeline.Events.Select(message => message.Kind));
        Assert.True(timeline.Events[^1].IsNoteOff);
    }

    [Fact]
    public void From_KeepsBendAsItsFourteenBitValue_AndIndexAtFindsTheFirstMessageAtATime()
    {
        var timeline = SoundTimeline.From(Midi((0, new Dry.PitchBendEvent(10_000)), (480, On(64)), (480, On(67)), (960, Off(64))));

        Assert.Equal((10_000 & 0x7F, 10_000 >> 7), (timeline.Events[0].Data1, timeline.Events[0].Data2));
        Assert.Equal(1, timeline.IndexAt(1));
        Assert.Equal(1, timeline.IndexAt(500));
        Assert.Equal(3, timeline.IndexAt(500.001));
        Assert.Equal(4, timeline.IndexAt(5000));
    }

    [Fact]
    public void From_ASong_HasItsNotesAtTheirTimes_AndEachTrackInItsOwnChunk()
    {
        var song = SoundTimeline.From(MidiWriter.ToBytes(TestSongs.FromAlphaTex(Tempos)));
        var two = SoundTimeline.From(MidiWriter.ToBytes(TestSongs.FromAlphaTex(TwoTracks)));

        Assert.Equal([0, 500, 1000, 1500, 2000, 3000, 4000, 5000, 10000, 10300, 10600, 10900],
            song.Events.Where(message => message.IsNoteOn).Select(message => Math.Round(message.Milliseconds)));
        var chunks = two.Events.Where(message => message.IsNoteOn).GroupBy(message => message.Chunk).ToList();
        Assert.Equal(2, chunks.Count);
        Assert.All(chunks, chunk => Assert.Equal(4, chunk.Count()));
        Assert.NotEqual(chunks[0].First().Channel, chunks[1].First().Channel);
    }

    [Fact]
    public void From_ManyMessagesAtTheSameTimes_KeepTheOrderTheThreeKeySortGave()
    {
        // 120 beats per minute: a quarter is 500 ms, and the ticks below are whole quarters, so the times are exact.
        const double MillisecondsPerQuarter = 500;
        var random = new Random(7);
        var tracks = new List<List<(long Tick, Dry.MidiEvent Event)>>();
        for (int track = 0; track < 3; track++)
        {
            var events = new List<(long Tick, Dry.MidiEvent Event)>();
            for (int index = 0; index < 600; index++)
            {
                long tick = random.Next(0, 12) * TicksPerQuarter;
                int key = random.Next(40, 80);
                Dry.MidiEvent midiEvent = random.Next(4) switch
                {
                    0 => On(key, channel: track),
                    1 => Off(key, channel: track),
                    2 => Control(7, random.Next(0, 127), channel: track),
                    _ => new Dry.ProgramChangeEvent((SevenBitNumber)random.Next(0, 127)) { Channel = (FourBitNumber)track },
                };
                events.Add((tick, midiEvent));
            }

            tracks.Add([.. events.OrderBy(item => item.Tick)]);
        }

        var chunks = new List<Dry.TrackChunk> { new(new Dry.SetTempoEvent(500_000)) };
        foreach (var track in tracks)
        {
            var chunk = new Dry.TrackChunk();
            long previous = 0;
            foreach (var (tick, midiEvent) in track)
            {
                midiEvent.DeltaTime = tick - previous;
                previous = tick;
                chunk.Events.Add(midiEvent);
            }

            chunks.Add(chunk);
        }

        using var stream = new MemoryStream();
        new Dry.MidiFile(chunks) { TimeDivision = new Dry.TicksPerQuarterNoteTimeDivision(TicksPerQuarter) }.Write(stream);

        var timeline = SoundTimeline.From(stream.ToArray());

        // The expected order is made the way the sort was written before: time, then note-offs / settings / note-ons, then the order in the file.
        var expected = tracks.SelectMany((track, chunk) => track.Select(item => Described(item.Event, chunk + 1, item.Tick * MillisecondsPerQuarter / TicksPerQuarter)))
            .Select((message, sequence) => (Message: message, Sequence: sequence))
            .OrderBy(item => item.Message.Milliseconds).ThenBy(item => OrderOf(item.Message)).ThenBy(item => item.Sequence)
            .Select(item => item.Message)
            .ToList();

        Assert.Equal(expected.Count, timeline.Events.Count);
        Assert.Equal(expected, timeline.Events);
    }

    [Fact]
    public void With_MergesTheAddedMessagesInPlayOrder_AsAFullSortOfAllWould()
    {
        // Notes and settings of a song at times that the clicks share, so ties of every kind meet.
        var song = SoundTimeline.From(Midi(
            (0, On(60)), (480, Off(60)), (480, On(62)), (480, Control(7, 90)), (960, Off(62)), (960, On(64)), (1440, Off(64))));
        var clicks = new[]
        {
            SoundEvent.Of(0, ClickTrack.ClickChunk, SoundEvent.NoteOnKind, 9, 76, 110),
            SoundEvent.Of(60, ClickTrack.ClickChunk, SoundEvent.NoteOffKind, 9, 76, 0),
            SoundEvent.Of(250, ClickTrack.ClickChunk, SoundEvent.NoteOffKind, 9, 77, 0),
            SoundEvent.Of(250, ClickTrack.ClickChunk, SoundEvent.NoteOnKind, 9, 77, 85),
            SoundEvent.Of(500, ClickTrack.ClickChunk, SoundEvent.NoteOnKind, 9, 77, 85),
            SoundEvent.Of(9999, ClickTrack.ClickChunk, SoundEvent.NoteOffKind, 9, 77, 0),
        };

        var merged = song.With(clicks);

        var expected = song.Events.Concat(clicks)
            .Select((message, sequence) => (Message: message, Sequence: sequence))
            .OrderBy(item => item.Message.Milliseconds).ThenBy(item => OrderOf(item.Message)).ThenBy(item => item.Sequence)
            .Select(item => item.Message)
            .ToList();
        Assert.Equal(expected, merged.Events);
        Assert.Equal(9999, merged.LengthMilliseconds);
        Assert.Equal(song.Events, song.With([]).Events);
    }

    [Fact]
    public void MidiWriter_InTwoSteps_MakesTheSameBytesAsAtOnce()
    {
        var score = TestSongs.FromAlphaTex(TwoTracks);

        byte[] atOnce = MidiWriter.ToBytes(score, out var playedAtOnce);
        var draft = MidiWriter.ToBytesInTwoSteps(score);

        Assert.Equal(atOnce, MidiWriter.Finish(draft.Bytes, draft.TrackNames));
        Assert.Equal(playedAtOnce.Select(bar => (bar.StartTick, bar.EndTick)), draft.PlayedBars.Select(bar => (bar.StartTick, bar.EndTick)));
    }

    private static int OrderOf(SoundEvent message) => message.IsNoteOff ? 0 : message.IsNoteOn ? 2 : 1;

    private static SoundEvent Described(Dry.MidiEvent midiEvent, int chunk, double milliseconds) => midiEvent switch
    {
        Dry.NoteOnEvent on => SoundEvent.Of(milliseconds, chunk, SoundEvent.NoteOnKind, on.Channel, on.NoteNumber, on.Velocity),
        Dry.NoteOffEvent off => SoundEvent.Of(milliseconds, chunk, SoundEvent.NoteOffKind, off.Channel, off.NoteNumber, off.Velocity),
        Dry.ControlChangeEvent control => SoundEvent.Of(milliseconds, chunk, SoundEvent.ControllerKind, control.Channel, control.ControlNumber, control.ControlValue),
        Dry.ProgramChangeEvent program => SoundEvent.Of(milliseconds, chunk, SoundEvent.ProgramKind, program.Channel, program.ProgramNumber, 0),
        _ => throw new InvalidOperationException("not used"),
    };

    [Fact]
    public void ChaseBefore_KeepsTheLastValueOfEachSetting_EveryParameterMessage_AndNoNotes()
    {
        var timeline = SoundTimeline.From(Midi(
            (0, new Dry.ProgramChangeEvent((SevenBitNumber)30)), (0, Control(101, 0)), (0, Control(100, 0)), (0, Control(6, 12)),
            (0, Control(7, 100)), (0, Control(7, 80, channel: 1)), (100, On(60)), (200, Control(7, 60)), (300, new Dry.PitchBendEvent(9000)),
            (400, new Dry.PitchBendEvent(8192)), (500, Off(60)), (960, Control(7, 20))));

        var chase = ChannelState.ChaseBefore(timeline, timeline.IndexAt(1000));

        Assert.Equal(
            [(0xC0, 30), (0xB0, 101), (0xB0, 100), (0xB0, 6), (0xB1, 7), (0xB0, 7), (0xE0, 0)],
            chase.Select(message => ((int)message.Status, (int)message.Data1)));
        Assert.Equal([80, 60], chase.Where(message => message.Data1 == 7).Select(message => (int)message.Data2));
        Assert.Equal(8192, chase[^1].Data1 | (chase[^1].Data2 << 7));
        Assert.Empty(ChannelState.ChaseBefore(timeline, 0));
    }
}
