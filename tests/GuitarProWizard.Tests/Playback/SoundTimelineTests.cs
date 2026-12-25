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

    private static readonly PlayedBar[] TwoBarsOfFour = [new PlayedBar(0, 2000, 4, 4, 500), new PlayedBar(2000, 4000, 4, 4, 500)];

    private static List<(double Milliseconds, int Key, int Velocity)> Onsets(IEnumerable<SoundEvent> clicks) =>
        [.. clicks.Where(click => click.IsNoteOn).Select(click => (click.Milliseconds, (int)click.Data1, (int)click.Data2))];

    [Fact]
    public void ClickSound_Click_KeepsTheUsualKeysAndVelocities_OnTheDrumChannelBeatsOnly()
    {
        var clicks = ClickTrack.For(TwoBarsOfFour, ClickTrack.LoudestVolumePercent, ClickSound.Click);

        Assert.Equal(
            [(0, 76, 110), (500, 77, 85), (1000, 77, 85), (1500, 77, 85), (2000, 76, 110), (2500, 77, 85), (3000, 77, 85), (3500, 77, 85)],
            Onsets(clicks));
        Assert.All(clicks, click => Assert.Equal((ClickTrack.ClickChunk, ClickTrack.DrumChannel), (click.Chunk, click.Channel)));
        Assert.Equal(Onsets(ClickTrack.For(TwoBarsOfFour)), Onsets(clicks));
    }

    [Fact]
    public void ClickSound_WoodBlock_PlaysTheClavesKeyOnEveryBeat_TheFirstBeatLouder()
    {
        var clicks = ClickTrack.For(TwoBarsOfFour, ClickTrack.LoudestVolumePercent, ClickSound.WoodBlock);

        var onsets = Onsets(clicks);
        Assert.Equal(8, onsets.Count);
        Assert.All(onsets, onset => Assert.Equal(ClickSounds.ClavesKey, onset.Key));
        Assert.Equal([110, 85, 85, 85, 110, 85, 85, 85], onsets.Select(onset => onset.Velocity));
        Assert.Equal([0, 500, 1000, 1500, 2000, 2500, 3000, 3500], onsets.Select(onset => onset.Milliseconds));
        Assert.All(clicks.Where(click => click.IsNoteOff), click => Assert.Equal(ClickSounds.ClavesKey, (int)click.Data1));
        Assert.All(clicks, click => Assert.Equal(ClickTrack.DrumChannel, click.Channel));
    }

    [Theory]
    [InlineData(ClickSound.Click)]
    [InlineData(ClickSound.WoodBlock)]
    public void ClickSound_BothSounds_FollowTheTimeSignatureAndTempoChanges_AndTheVolume(ClickSound sound)
    {
        // 6/8 at 250 ms an eighth, then a bar of 2/4 at 1000 ms a beat (a tempo change).
        var bars = new[] { new PlayedBar(0, 1500, 6, 8, 250), new PlayedBar(1500, 3500, 2, 4, 1000) };

        var onsets = Onsets(ClickTrack.For(bars, 50, sound));

        Assert.Equal([0, 250, 500, 750, 1000, 1250, 1500, 2500], onsets.Select(onset => onset.Milliseconds));
        Assert.Equal(ClickTrack.VelocityAt(ClickTrack.FirstBeatVelocity, 50), onsets[0].Velocity);
        Assert.Equal(ClickTrack.VelocityAt(ClickTrack.BeatVelocity, 50), onsets[1].Velocity);
        Assert.Equal(ClickTrack.VelocityAt(ClickTrack.FirstBeatVelocity, 50), onsets[6].Velocity);
        Assert.Empty(ClickTrack.For(bars, ClickTrack.SilentVolumePercent, sound));
    }

    [Fact]
    public void ClickSound_WithClicks_AddsTheChosenSoundToTheSong()
    {
        var song = SoundTimeline.From(Midi((0, On(60)), (480, Off(60))));

        var wood = ClickTrack.WithClicks(song, TwoBarsOfFour, ClickTrack.LoudestVolumePercent, ClickSound.WoodBlock);

        Assert.Equal(song.Events.Count + 16, wood.Events.Count);
        Assert.Equal([ClickSounds.ClavesKey], wood.Events.Where(message => message.Chunk == ClickTrack.ClickChunk).Select(message => (int)message.Data1).Distinct());
    }

    [Fact]
    public void ClickSounds_NameBothSounds_AndBothCountInLengths()
    {
        Assert.Equal(["Click", "Wood block"], Enum.GetValues<ClickSound>().Select(ClickSounds.Label));
        Assert.Equal(["1 bar", "2 bars"], new[] { ClickSounds.OneBar, ClickSounds.TwoBars }.Select(ClickSounds.CountInLabel));
        Assert.Equal(ClickSounds.OneBar, ClickSounds.CountInBarsOf(0));
        Assert.Equal(ClickSounds.OneBar, ClickSounds.CountInBarsOf(3));
        Assert.Equal(ClickSounds.TwoBars, ClickSounds.CountInBarsOf(2));
    }

    [Fact]
    public void CountIn_OneBar_ClicksTheBarBeforeTheStart_AndTwoBarsClickTwo()
    {
        var one = ClickTrack.CountInBefore(TwoBarsOfFour, 2000)!;
        var two = ClickTrack.CountInBefore(TwoBarsOfFour, 2000, ClickTrack.LoudestVolumePercent, ClickSound.Click, ClickSounds.TwoBars)!;

        Assert.Equal(2000, one.LengthMilliseconds);
        Assert.Equal([(0, 76, 110), (500, 77, 85), (1000, 77, 85), (1500, 77, 85)], Onsets(one.Clicks));
        Assert.Equal(4000, two.LengthMilliseconds);
        Assert.Equal(
            [(0, 76, 110), (500, 77, 85), (1000, 77, 85), (1500, 77, 85), (2000, 76, 110), (2500, 77, 85), (3000, 77, 85), (3500, 77, 85)],
            Onsets(two.Clicks));
        Assert.Equal(8, two.Clicks.Count(click => click.IsNoteOff));
    }

    [Fact]
    public void CountIn_TwoBarsFromTheMiddleOfABar_FallOnTheSongsOwnBeats()
    {
        var bars = new[] { new PlayedBar(0, 2000, 4, 4, 500), new PlayedBar(2000, 4000, 4, 4, 500), new PlayedBar(4000, 6000, 4, 4, 500) };
        double start = 4750;

        var countIn = ClickTrack.CountInBefore(bars, start, ClickTrack.LoudestVolumePercent, ClickSound.WoodBlock, ClickSounds.TwoBars)!;

        var metronome = Onsets(ClickTrack.For(bars, ClickTrack.LoudestVolumePercent, ClickSound.WoodBlock)).Select(onset => onset.Milliseconds).ToList();
        var onsets = Onsets(countIn.Clicks);
        Assert.Equal(4000, countIn.LengthMilliseconds);
        Assert.Equal(8, onsets.Count);
        Assert.All(onsets, onset => Assert.Contains(start - countIn.LengthMilliseconds + onset.Milliseconds, metronome));
        // The real first beats of bars 2 and 3 (2000 and 4000 ms) carry the loud click.
        Assert.Equal(2, onsets.Count(onset => onset.Velocity == ClickTrack.FirstBeatVelocity));
        Assert.Equal(110, onsets.Single(onset => start - countIn.LengthMilliseconds + onset.Milliseconds == 4000).Velocity);
        Assert.Equal(110, onsets.Single(onset => start - countIn.LengthMilliseconds + onset.Milliseconds == 2000).Velocity);
    }

    [Fact]
    public void CountIn_TwoBarsAtTheStartOfTheSong_CarryTheFirstMeterBack()
    {
        var countIn = ClickTrack.CountInBefore(TwoBarsOfFour, 0, ClickTrack.LoudestVolumePercent, ClickSound.Click, ClickSounds.TwoBars)!;

        var onsets = Onsets(countIn.Clicks);
        Assert.Equal(4000, countIn.LengthMilliseconds);
        Assert.Equal([0, 500, 1000, 1500, 2000, 2500, 3000, 3500], onsets.Select(onset => onset.Milliseconds));
        Assert.Equal([76, 77, 77, 77, 76, 77, 77, 77], onsets.Select(onset => onset.Key));
    }

    [Fact]
    public void CountIn_AnyOtherLength_CountsAsOneBar()
    {
        var odd = ClickTrack.CountInBefore(TwoBarsOfFour, 2000, ClickTrack.LoudestVolumePercent, ClickSound.Click, 5)!;

        Assert.Equal(2000, odd.LengthMilliseconds);
        Assert.Equal(4, odd.Clicks.Count(click => click.IsNoteOn));
    }

    [Fact]
    public void CountIn_APickup_CountsInOneFullBarOfItsOwnSignature_AndTwoBarsCountTwoOfThem()
    {
        // A 3/4 pickup of one beat (500 ms a beat) before bars of 4/4: the count-in is the pickup's own 3/4 bar, not the next bar's four beats.
        // The pickup is the third beat of its bar, so the count ends before beat 3.
        var bars = new[] { new PlayedBar(0, 500, 3, 4, 500, LeadMilliseconds: 1000), new PlayedBar(500, 2500, 4, 4, 500) };

        var one = ClickTrack.CountInBefore(bars, 0)!;
        var two = ClickTrack.CountInBefore(bars, 0, ClickTrack.LoudestVolumePercent, ClickSound.Click, ClickSounds.TwoBars)!;

        Assert.Equal(1500, one.LengthMilliseconds);
        Assert.Equal([(0, 77, 85), (500, 76, 110), (1000, 77, 85)], Onsets(one.Clicks));
        Assert.Equal(3000, two.LengthMilliseconds);
        Assert.Equal([77, 76, 77, 77, 76, 77], Onsets(two.Clicks).Select(onset => onset.Key));
        Assert.Equal([0, 500, 1000, 1500, 2000, 2500], Onsets(two.Clicks).Select(onset => onset.Milliseconds));
    }

    [Fact]
    public void CountIn_NoPlayedBarAtTheStart_IsNull()
    {
        Assert.Null(ClickTrack.CountInBefore(TwoBarsOfFour, 9999, ClickTrack.LoudestVolumePercent, ClickSound.Click, ClickSounds.TwoBars));
        Assert.Null(ClickTrack.CountInBefore([], 0));
    }

    [Theory]
    [InlineData(0, ClickBeat.FirstBeat)]
    [InlineData(99, ClickBeat.FirstBeat)]
    [InlineData(101, ClickBeat.None)]
    [InlineData(500, ClickBeat.Beat)]
    [InlineData(1700, ClickBeat.None)]
    [InlineData(2000, ClickBeat.FirstBeat)]
    [InlineData(3500, ClickBeat.Beat)]
    [InlineData(4000, ClickBeat.None)]
    [InlineData(-1500, ClickBeat.None)]
    public void BeatDot_LightsOnEveryClickBeat_BrighterOnTheFirst_AndIsDarkOutsideTheBars(double milliseconds, ClickBeat expected)
    {
        Assert.Equal(expected, ClickTrack.BeatAt(TwoBarsOfFour, milliseconds));
    }

    [Theory]
    [InlineData(ClickSounds.OneBar, 10, ClickBeat.FirstBeat)]
    [InlineData(ClickSounds.OneBar, 510, ClickBeat.Beat)]
    [InlineData(ClickSounds.OneBar, 300, ClickBeat.None)]
    [InlineData(ClickSounds.TwoBars, 10, ClickBeat.FirstBeat)]
    [InlineData(ClickSounds.TwoBars, 2010, ClickBeat.FirstBeat)]
    [InlineData(ClickSounds.TwoBars, 3510, ClickBeat.Beat)]
    public void BeatDot_DuringACountIn_LightsWithItsClicks_WhateverTheVolume(int countInBars, double countInTime, ClickBeat expected)
    {
        // The play starts at 4000 ms; the count-in is made at full volume (the dot ignores the volume), and the real one at volume Off has no clicks.
        var bars = new[] { new PlayedBar(0, 2000, 4, 4, 500), new PlayedBar(2000, 4000, 4, 4, 500), new PlayedBar(4000, 6000, 4, 4, 500) };
        var silent = ClickTrack.CountInBefore(bars, 4000, ClickTrack.SilentVolumePercent, ClickSound.Click, countInBars)!;
        var full = ClickTrack.CountInBefore(bars, 4000, ClickTrack.LoudestVolumePercent, ClickSound.Click, countInBars)!;

        double songTime = 4000 - full.LengthMilliseconds + countInTime;
        Assert.Empty(silent.Clicks);
        Assert.Equal(full.LengthMilliseconds, silent.LengthMilliseconds);
        Assert.Equal(expected, ClickTrack.CountInBeatAt(full, 4000, songTime));
    }

    [Fact]
    public void BeatDot_FollowsTheSignatureAndTempo_NotTheClickVolume()
    {
        // 6/8 at 250 ms an eighth: every eighth lights, the first of the bar brighter. A fast beat lights for half of it only.
        var bars = new[] { new PlayedBar(0, 1500, 6, 8, 250), new PlayedBar(1500, 1700, 2, 4, 100) };

        Assert.Equal(ClickBeat.FirstBeat, ClickTrack.BeatAt(bars, 10));
        Assert.Equal(ClickBeat.Beat, ClickTrack.BeatAt(bars, 760));
        Assert.Equal(ClickBeat.None, ClickTrack.BeatAt(bars, 900));
        Assert.Equal(ClickBeat.FirstBeat, ClickTrack.BeatAt(bars, 1510));
        Assert.Equal(ClickBeat.None, ClickTrack.BeatAt(bars, 1560));
        Assert.Equal(ClickBeat.Beat, ClickTrack.BeatAt(bars, 1610));
        Assert.Equal(ClickBeat.None, ClickTrack.BeatAt([], 0));
        // The dot never looks at the volume: the same beats with the clicks silent.
        Assert.Empty(ClickTrack.For(bars, ClickTrack.SilentVolumePercent));
    }


    private static byte[] Finished(MidiWriter.MidiDraft draft) => MidiWriter.Finish(draft.Bytes, draft.TrackNames);

    private const string RepeatedBars = "\\tempo 100 . :4 1.6 1.6 1.6 1.6 | \\ro 2.6 2.6 2.6 2.6 | \\rc 3 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 |";

    [Fact]
    public void StraightThrough_PlaysEachBarOnce_InTheOrderWritten_AndKeepsEveryNoteEnd()
    {
        var score = TestSongs.FromAlphaTex(RepeatedBars);
        var asWritten = MidiWriter.ToBytesInTwoSteps(score);
        var straight = MidiWriter.ToBytesInTwoSteps(score, playsRepeats: false);

        var writtenSong = SoundTimeline.From(Finished(asWritten));
        var straightSong = SoundTimeline.From(Finished(straight));

        Assert.Equal(32, writtenSong.Events.Count(message => message.IsNoteOn));
        Assert.Equal(16, straightSong.Events.Count(message => message.IsNoteOn));
        Assert.Equal(16, straightSong.Events.Count(message => message.IsNoteOff));
        Assert.Equal([0, 1, 2, 3], straight.PlayedBars.Select(played => (int)played.Bar.Index));
        Assert.Equal(4 * 2400, straightSong.LengthMilliseconds, 5);
        var starts = straightSong.Events.Where(message => message.IsNoteOn).Select(message => message.Milliseconds).ToList();
        Assert.Equal(starts.OrderBy(start => start), starts);
        Assert.Equal(15 * 600, starts[^1], 5);
    }

    [Fact]
    public void StraightThrough_OfASongWithoutRepeats_IsTheSameSongAsWritten()
    {
        var score = TestSongs.FromAlphaTex(Tempos);

        var asWritten = Finished(MidiWriter.ToBytesInTwoSteps(score));
        var straight = Finished(MidiWriter.ToBytesInTwoSteps(score, playsRepeats: false));

        Assert.Equal(asWritten, straight);
    }
}
