using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Playback;
using Melanchall.DryWetMidi.Common;
using Dry = Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.Playback;

public class PlaybackEngineTests
{
    private const int TicksPerQuarter = 480;

    private sealed class HandClock : IPlaybackClock
    {
        public double Milliseconds { get; set; }
    }

    /// <summary>Keeps what was sent as short words: "on 60", "off 60", "cc 7=90 ch1", "program 25".</summary>
    private sealed class SentList : ISoundOutput
    {
        public List<string> Sent { get; } = [];

        /// <summary>False like a Windows output that has not been opened yet.</summary>
        public bool IsOpen { get; set; } = true;

        /// <summary>The setting messages the device is said to hold already, as packed numbers.</summary>
        public HashSet<int> Holds { get; } = [];

        public bool HasSetting(int message) => Holds.Contains(message);

        /// <summary>How often the device was opened (a Windows output counts its openings).</summary>
        public int Opened { get; set; }

        /// <summary>False while the device cannot be opened again.</summary>
        public bool IsAvailable { get; set; } = true;

        public void Send(int message)
        {
            int status = message & 0xFF;
            int data1 = (message >> 8) & 0x7F;
            int data2 = (message >> 16) & 0x7F;
            int channel = status & 0x0F;
            string where = channel == 0 ? "" : $" ch{channel}";
            Sent.Add((status & 0xF0) switch
            {
                0x90 => $"on {data1}{where}",
                0x80 => $"off {data1}{where}",
                0xB0 => $"cc {data1}={data2}{where}",
                0xC0 => $"program {data1}{where}",
                _ => $"other {status:X2}",
            });
        }

        /// <summary>What was sent since the last look, without the 16 channel resets and all-notes-offs.</summary>
        public List<string> Take()
        {
            var taken = Sent.Where(word => !word.StartsWith("cc 121", StringComparison.Ordinal) && !word.StartsWith("cc 123", StringComparison.Ordinal)).ToList();
            Sent.Clear();
            return taken;
        }
    }

    /// <summary>At 120 a quarter is 500 ms: an instrument at 0, then the keys as quarter notes 400 ms long, one every 500 ms.</summary>
    private static SoundTimeline Song(params int[] keys)
    {
        var chunk = new Dry.TrackChunk(new Dry.ProgramChangeEvent((SevenBitNumber)25));
        for (int index = 0; index < keys.Length; index++)
        {
            chunk.Events.Add(new Dry.NoteOnEvent((SevenBitNumber)keys[index], (SevenBitNumber)100) { DeltaTime = index == 0 ? 0 : 96 });
            chunk.Events.Add(new Dry.NoteOffEvent((SevenBitNumber)keys[index], (SevenBitNumber)0) { DeltaTime = 384 });
        }

        using var stream = new MemoryStream();
        new Dry.MidiFile(chunk) { TimeDivision = new Dry.TicksPerQuarterNoteTimeDivision(TicksPerQuarter) }.Write(stream);
        return SoundTimeline.From(stream.ToArray());
    }

    /// <summary>A device that takes time: every message moves the hand clock on, as a Windows synth does (about a tenth of a millisecond each).</summary>
    private sealed class SlowOutput(HandClock clock, double millisecondsPerMessage) : ISoundOutput
    {
        public int Count { get; private set; }

        public double MillisecondsPerMessage { get; set; } = millisecondsPerMessage;

        public void Send(int message)
        {
            Count++;
            clock.Milliseconds += MillisecondsPerMessage;
        }
    }

    /// <summary>Notes only, no instrument message: nothing in it changes a channel.</summary>
    private static SoundTimeline NotesOnly(params int[] keys)
    {
        var chunk = new Dry.TrackChunk();
        for (int index = 0; index < keys.Length; index++)
        {
            chunk.Events.Add(new Dry.NoteOnEvent((SevenBitNumber)keys[index], (SevenBitNumber)100) { DeltaTime = index == 0 ? 0 : 96 });
            chunk.Events.Add(new Dry.NoteOffEvent((SevenBitNumber)keys[index], (SevenBitNumber)0) { DeltaTime = 384 });
        }

        using var stream = new MemoryStream();
        new Dry.MidiFile(chunk) { TimeDivision = new Dry.TicksPerQuarterNoteTimeDivision(TicksPerQuarter) }.Write(stream);
        return SoundTimeline.From(stream.ToArray());
    }

    private static int Resets(SentList output) => output.Sent.Count(word => word.StartsWith("cc 121", StringComparison.Ordinal) || word.StartsWith("cc 123", StringComparison.Ordinal));

    [Fact]
    public void APreviewAfterASong_IsHeardWithItsOwnVolumeAndPan_NotWithThoseTheSongLeft()
    {
        var (engine, clock, output) = NewEngine();
        var chunk = new Dry.TrackChunk(
            new Dry.ControlChangeEvent((SevenBitNumber)7, (SevenBitNumber)16),
            new Dry.ControlChangeEvent((SevenBitNumber)10, (SevenBitNumber)0),
            new Dry.NoteOnEvent((SevenBitNumber)60, (SevenBitNumber)100),
            new Dry.NoteOffEvent((SevenBitNumber)60, (SevenBitNumber)0) { DeltaTime = 384 });
        using var stream = new MemoryStream();
        new Dry.MidiFile(chunk) { TimeDivision = new Dry.TicksPerQuarterNoteTimeDivision(TicksPerQuarter) }.Write(stream);
        engine.Play(SoundTimeline.From(stream.ToArray()), 0);
        // Past the lead of the play, so the song's volume and pan are sent.
        PumpAt(engine, clock, 1100);
        engine.Stop();
        var track = new AlphaTab.Model.Track();
        track.PlaybackInfo.Volume = 13;
        track.PlaybackInfo.Balance = 8;

        engine.Play(SoundTimeline.From(EditorPlayback.PreviewPitchesMidi(track, [64])!), 0);
        PumpAt(engine, clock, 1300);

        var sent = output.Take();
        var beforeTheNote = sent.Take(sent.IndexOf("on 64")).ToList();
        Assert.Equal("cc 7=104", beforeTheNote.Last(word => word.StartsWith("cc 7=", StringComparison.Ordinal)));
        Assert.Equal("cc 10=64", beforeTheNote.Last(word => word.StartsWith("cc 10=", StringComparison.Ordinal)));
    }

    [Fact]
    public void SetChannelController_SendsTheControllerAtOnce_AndTheChaseAfterASeekUsesItInsteadOfTheSongsValue()
    {
        var (engine, _, output) = NewEngine();
        var chunk = new Dry.TrackChunk(new Dry.ControlChangeEvent((SevenBitNumber)7, (SevenBitNumber)100));
        chunk.Events.Add(new Dry.NoteOnEvent((SevenBitNumber)60, (SevenBitNumber)100) { DeltaTime = 96 });
        chunk.Events.Add(new Dry.NoteOffEvent((SevenBitNumber)60, (SevenBitNumber)0) { DeltaTime = 384 });
        using var stream = new MemoryStream();
        new Dry.MidiFile(chunk) { TimeDivision = new Dry.TicksPerQuarterNoteTimeDivision(TicksPerQuarter) }.Write(stream);
        engine.Play(SoundTimeline.From(stream.ToArray()), 0);
        output.Take();

        engine.SetChannelController(0, 7, 47);

        Assert.Equal(["cc 7=47"], output.Take());
        engine.Seek(100);
        Assert.Contains("cc 7=47", output.Take());
    }

    [Fact]
    public void SetChannelController_IsForgottenWhenAnotherSongStarts()
    {
        var (engine, _, output) = NewEngine();
        engine.Play(Song(60), 0);
        engine.SetChannelController(0, 7, 47);
        output.Take();

        engine.Play(Song(60), 0);

        Assert.DoesNotContain("cc 7=47", output.Take());
    }

    [Fact]
    public void Play_RightAfterAStop_DoesNotEndTheNotesAndResetTheChannelsAgain()
    {
        var (engine, _, output) = NewEngine();
        engine.Play(Song(60, 62), 0);
        engine.Stop();
        output.Sent.Clear();

        engine.Play(Song(60, 62), 0);

        Assert.Equal(0, Resets(output));
        Assert.Empty(output.Take());
    }

    [Fact]
    public void Play_AfterNotesWentOut_EndsThemAndResetsTheChannels()
    {
        var (engine, clock, output) = NewEngine();
        engine.Play(Song(60, 62), 0);
        PumpAt(engine, clock, 1010);
        output.Sent.Clear();

        engine.Play(Song(60, 62), 0);

        Assert.Equal(16 + 16, Resets(output));
        Assert.Contains("off 60", output.Sent);
    }

    [Fact]
    public void Play_LeavesOutASettingTheDeviceHoldsAlready_AndSendsTheOthers()
    {
        var (engine, _, output) = NewEngine();
        output.Holds.Add(0xC0 | (25 << 8));

        engine.Play(TwoInstruments(), 700);

        Assert.Equal(["program 33 ch1"], output.Take());
    }

    /// <summary>Instrument 25 on the first channel and 33 on the second, then one note.</summary>
    private static SoundTimeline TwoInstruments()
    {
        var chunk = new Dry.TrackChunk(
            new Dry.ProgramChangeEvent((SevenBitNumber)25),
            new Dry.ProgramChangeEvent((SevenBitNumber)33) { Channel = (FourBitNumber)1 },
            new Dry.NoteOnEvent((SevenBitNumber)60, (SevenBitNumber)100),
            new Dry.NoteOffEvent((SevenBitNumber)60, (SevenBitNumber)0) { DeltaTime = 4 * TicksPerQuarter });

        using var stream = new MemoryStream();
        new Dry.MidiFile(chunk) { TimeDivision = new Dry.TicksPerQuarterNoteTimeDivision(TicksPerQuarter) }.Write(stream);
        return SoundTimeline.From(stream.ToArray());
    }

    [Fact]
    public void Play_StartsTheClockAfterTheSettingsAreSent_SoASlowDeviceNeverMakesTheFirstNoteLate()
    {
        var clock = new HandClock { Milliseconds = 1000 };
        var output = new SlowOutput(clock, 1);
        var engine = new PlaybackEngine(output, clock);

        engine.Play(Song(60, 62), 0);

        double sentAt = clock.Milliseconds;
        Assert.True(sentAt >= 1000 + 32);
        int before = output.Count;
        PumpAt(engine, clock, sentAt + PlaybackEngine.LeadMilliseconds - 1);
        Assert.Equal(before, output.Count);
        PumpAt(engine, clock, sentAt + PlaybackEngine.LeadMilliseconds);
        Assert.Equal(before + 2, output.Count);
        Assert.Equal(0, engine.Report.MostLateMilliseconds);
    }

    [Fact]
    public void ALoopWithOnlyNotes_GoesRoundWithoutAResetOrAChase_SoItsFirstNoteIsNotLate()
    {
        var (engine, clock, output) = NewEngine();
        engine.SetLoop(0, 1000);
        engine.Play(NotesOnly(60, 62, 64), 0);
        PumpAt(engine, clock, 1010 + 600);
        output.Sent.Clear();

        PumpAt(engine, clock, 1010 + 1000);

        Assert.Equal(["off 62", "on 60"], output.Take());
        Assert.Equal(0, Resets(output));
    }

    [Fact]
    public void ALoopLeftInTheSecondRound_GoesOnWithoutABreak_AtTheSpeedThePlayHasNow()
    {
        var (engine, clock, output) = NewEngine();
        engine.SetLoop(0, 1000);
        engine.SetSpeedTrainer(new SpeedTrainer(100, 150));
        engine.Play(NotesOnly(60, 62, 64, 65), 0);
        PumpAt(engine, clock, 1010 + 600);
        // The second round starts at clock 2010 and plays 5% faster.
        PumpAt(engine, clock, 2010 + (100 / 1.05));
        output.Sent.Clear();

        engine.EndLoop(null);

        Assert.Empty(output.Sent);
        PumpAt(engine, clock, 2010 + (420 / 1.05));
        PumpAt(engine, clock, 2010 + (510 / 1.05));
        PumpAt(engine, clock, 2010 + (950 / 1.05));
        Assert.Equal(["off 60", "on 62", "off 62"], output.Take());
        PumpAt(engine, clock, 2010 + (1010 / 1.05));
        Assert.Equal(["on 64"], output.Take());
        Assert.Equal(105, engine.SpeedPercent);
    }

    [Fact]
    public void ALoopedSelectionWhoseLoopIsLeft_StopsAtItsEnd()
    {
        var (engine, clock, output) = NewEngine();
        engine.SetLoop(0, 1000);
        engine.Play(NotesOnly(60, 62, 64), 0);
        PumpAt(engine, clock, 1010 + 600);
        output.Sent.Clear();

        engine.EndLoop(1000);
        PumpAt(engine, clock, 1010 + 1100);

        Assert.Equal(["off 62"], output.Take());
        PumpAt(engine, clock, 1010 + 3000);
        Assert.False(engine.IsPlaying);
        Assert.Empty(output.Take());
    }

    [Fact]
    public void ALoopWithASettingInIt_ResetsAndChasesAtEveryRound()
    {
        var (engine, clock, output) = NewEngine();
        engine.SetLoop(0, 1000);
        engine.Play(Song(60, 62, 64), 0);
        PumpAt(engine, clock, 1010 + 600);
        output.Sent.Clear();

        PumpAt(engine, clock, 1010 + 1000);

        Assert.Equal(16, output.Sent.Count(word => word.StartsWith("cc 121", StringComparison.Ordinal)));
        Assert.Contains("program 25", output.Sent);
    }

    [Fact]
    public void Seek_WhilePlaying_ResetsTheChannelsAgain()
    {
        var (engine, clock, output) = NewEngine();
        engine.Play(Song(60, 62), 0);
        PumpAt(engine, clock, 1010);
        output.Sent.Clear();

        engine.Seek(500);

        Assert.Equal(16, output.Sent.Count(word => word.StartsWith("cc 121", StringComparison.Ordinal)));
    }

    private static (PlaybackEngine Engine, HandClock Clock, SentList Output) NewEngine()
    {
        var clock = new HandClock { Milliseconds = 1000 };
        var output = new SentList();
        return (new PlaybackEngine(output, clock), clock, output);
    }

    private static void PumpAt(PlaybackEngine engine, HandClock clock, double milliseconds)
    {
        clock.Milliseconds = milliseconds;
        engine.Pump();
    }

    private const double EightHours = 8 * 60 * 60 * 1000;

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void APumpAfterTheSleepOfThePc_EndsThePlayAtThePlaceReached(bool loops, bool hasTrainer)
    {
        var (engine, clock, output) = NewEngine();
        int finished = 0;
        engine.Finished += () => finished++;
        if (loops)
        {
            engine.SetLoop(0, 1000);
        }

        engine.SetSpeedTrainer(hasTrainer ? new SpeedTrainer(100, 150) : null);
        engine.Play(Song(60, 62, 64, 65), 0);
        PumpAt(engine, clock, 1010);
        PumpAt(engine, clock, 1010 + 600);
        output.Take();

        PumpAt(engine, clock, 1010 + 600 + EightHours);

        Assert.Equal(1, finished);
        Assert.False(engine.IsPlaying);
        Assert.True(engine.StoppedAfterSleep);
        Assert.Equal(600, engine.Position, 3);
        Assert.Equal(600, engine.PlaceBeforeSleep!.Value, 3);
        var sent = output.Take();
        Assert.Contains("off 62", sent);
        Assert.DoesNotContain(sent, word => word.StartsWith("on ", StringComparison.Ordinal));
    }

    [Fact]
    public void AGapOfOneSecond_PlaysOn()
    {
        var (engine, clock, _) = NewEngine();
        engine.Play(Song(60, 62, 64, 65), 0);
        PumpAt(engine, clock, 1010);

        PumpAt(engine, clock, 2010);

        Assert.True(engine.IsPlaying);
        Assert.False(engine.StoppedAfterSleep);
        Assert.Null(engine.PlaceBeforeSleep);
    }

    [Fact]
    public void APlayLongAfterTheLastOne_PlaysNormally()
    {
        var (engine, clock, output) = NewEngine();
        engine.Play(Song(60, 62), 0);
        PumpAt(engine, clock, 1010);
        engine.Stop();
        output.Take();
        clock.Milliseconds += 10 * 60 * 1000;

        engine.Play(Song(60, 62), 0);
        PumpAt(engine, clock, clock.Milliseconds + PlaybackEngine.LeadMilliseconds);

        Assert.True(engine.IsPlaying);
        Assert.Contains("on 60", output.Take());
    }

    [Fact]
    public void APumpThatItselfTakesSixSeconds_DoesNotEndThePlay()
    {
        var clock = new HandClock { Milliseconds = 1000 };
        var output = new SlowOutput(clock, 0);
        var engine = new PlaybackEngine(output, clock);
        engine.Play(Song(60, 62, 64, 65), 0, endOfMusic: 60_000);
        output.MillisecondsPerMessage = 6000;
        PumpAt(engine, clock, 1010);
        output.MillisecondsPerMessage = 0;

        PumpAt(engine, clock, clock.Milliseconds + 1);

        Assert.True(engine.IsPlaying);
        Assert.False(engine.StoppedAfterSleep);
    }

    [Fact]
    public void ASleepInTheCountIn_EndsThePlayBeforeTheSongStarted()
    {
        var (engine, clock, _) = NewEngine();
        engine.Play(Song(60, 62), 0, countIn: ClickTrack.CountInBefore([new PlayedBar(0, 2000, 4, 4)], 0)!);
        PumpAt(engine, clock, 1010);

        PumpAt(engine, clock, 1010 + EightHours);

        Assert.False(engine.IsPlaying);
        Assert.True(engine.PlaceBeforeSleep < 0);
        Assert.Equal(0, engine.Position, 3);
    }

    [Fact]
    public void AStopAfterASleep_BeforeTheNextPump_KeepsThePlaceReached()
    {
        var (engine, clock, _) = NewEngine();
        engine.Play(Song(60, 62, 64, 65), 0);
        PumpAt(engine, clock, 1010);
        PumpAt(engine, clock, 1010 + 600);
        clock.Milliseconds += EightHours;

        engine.Stop();

        Assert.True(engine.StoppedAfterSleep);
        Assert.Equal(600, engine.Position, 3);
    }

    [Fact]
    public void ChangingTheTimeline_FirstSendsWhatBecameDueSinceTheLastPump()
    {
        var (engine, clock, output) = NewEngine();
        engine.Play(Song(60, 62), 0);
        PumpAt(engine, clock, 1010);
        PumpAt(engine, clock, 1010 + 398);
        output.Take();
        clock.Milliseconds = 1010 + 403;

        engine.ChangeTimeline(Song(60, 62));

        Assert.Equal(["off 60"], output.Take());
        PumpAt(engine, clock, 1010 + 500);
        Assert.Equal(["on 62"], output.Take());
    }

    [Fact]
    public void ChangingTheTimelineAtTheTimeOfAMessage_SendsItOnce()
    {
        var (engine, clock, output) = NewEngine();
        engine.Play(Song(60, 62), 0);
        PumpAt(engine, clock, 1010);
        PumpAt(engine, clock, 1010 + 450);
        output.Take();
        clock.Milliseconds = 1010 + 500;

        engine.ChangeTimeline(Song(60, 62));
        engine.Pump();

        Assert.Equal(["on 62"], output.Take());
    }

    [Fact]
    public void ChangingTheTimelinePastTheEndOfALoop_SendsNothingOfWhatLiesBehindIt()
    {
        var (engine, clock, output) = NewEngine();
        engine.SetLoop(0, 500);
        engine.Play(Song(60, 62), 0);
        PumpAt(engine, clock, 1010);
        PumpAt(engine, clock, 1010 + 450);
        output.Take();
        clock.Milliseconds = 1010 + 505;

        engine.ChangeTimeline(Song(60, 62));

        Assert.DoesNotContain("on 62", output.Take());
    }

    [Fact]
    public void ChangingTheTimelineDuringTheCountIn_KeepsANoteAHairBeforeTheStart()
    {
        var (engine, clock, output) = NewEngine();
        engine.Play(Song(60, 62), 500.0004, countIn: ClickTrack.CountInBefore([new PlayedBar(0, 2000, 4, 4)], 0)!);
        PumpAt(engine, clock, 1010);

        engine.ChangeTimeline(Song(60, 62));
        PumpEvery10(engine, clock, 1010 + 2100);

        Assert.Single(output.Take(), "on 62");
    }

    [Fact]
    public void AnOutputOpenedAgainWhilePlaying_GetsTheSettingsOfThePlaceAgain_AndTheNotesGoOn()
    {
        var (engine, clock, output) = NewEngine();
        output.Opened = 1;
        engine.Play(Song(60, 62, 64), 0);
        PumpAt(engine, clock, 1600);
        output.Take();

        output.Opened = 2;
        PumpAt(engine, clock, 1610);

        var sent = output.Take();
        Assert.Contains("program 25", sent);
        Assert.DoesNotContain(sent, word => word.StartsWith("off", StringComparison.Ordinal));
        Assert.True(engine.IsPlaying);

        PumpAt(engine, clock, 1620);
        Assert.DoesNotContain("program 25", output.Take());
    }

    [Fact]
    public void AnOutputOpenedForTheFirstTimeWhilePlaying_NeedsNoSecondChase()
    {
        var (engine, clock, output) = NewEngine();
        engine.Play(Song(60, 62, 64), 700);
        output.Take();

        output.Opened = 1;
        PumpAt(engine, clock, 1020);

        Assert.DoesNotContain("program 25", output.Take());
    }

    [Fact]
    public void AnOutputThatStaysClosedWhilePlaying_EndsThePlayAndSaysSo()
    {
        var (engine, clock, output) = NewEngine();
        int lost = 0;
        engine.OutputLost += () => lost++;
        output.Opened = 1;
        engine.Play(Song(60, 62, 64, 66, 67, 69, 71, 72, 74), 0);
        PumpAt(engine, clock, 1600);

        (output.IsOpen, output.IsAvailable) = (false, false);
        PumpAt(engine, clock, 1700);
        PumpAt(engine, clock, 1700 + PlaybackEngine.OutputLostMilliseconds - 1);

        Assert.True(engine.IsPlaying);
        Assert.Equal(0, lost);

        PumpAt(engine, clock, 1700 + PlaybackEngine.OutputLostMilliseconds + 1);
        PumpAt(engine, clock, 1700 + PlaybackEngine.OutputLostMilliseconds + 10);

        Assert.False(engine.IsPlaying);
        Assert.Equal(1, lost);
    }

    [Fact]
    public void AnOutputThatCameBackWithinTheWait_KeepsPlaying()
    {
        var (engine, clock, output) = NewEngine();
        int lost = 0;
        engine.OutputLost += () => lost++;
        output.Opened = 1;
        engine.Play(Song(60, 62, 64, 66, 67, 69, 71, 72, 74), 0);
        (output.IsOpen, output.IsAvailable) = (false, false);
        PumpAt(engine, clock, 1700);

        (output.IsOpen, output.IsAvailable) = (true, true);
        output.Opened = 2;
        PumpAt(engine, clock, 1700 + PlaybackEngine.OutputLostMilliseconds + 500);

        Assert.True(engine.IsPlaying);
        Assert.Equal(0, lost);
    }

    [Fact]
    public void Report_CountsTheNotesSent_TheLateOnesSkipped_AndTheLatestNoteThatWentOut()
    {
        var (engine, clock, _) = NewEngine();
        engine.Play(Song(60, 62, 64), 0);

        PumpAt(engine, clock, 1010);
        PumpAt(engine, clock, 1510 + 80);
        PumpAt(engine, clock, 2010 + 500 + 250);

        Assert.Equal(new PlayReport(2, 1, 80), engine.Report);
        engine.Play(Song(60), 0);
        Assert.True(engine.Report.IsEmpty);
    }

    [Fact]
    public void Play_ResetsTheChannels_ThenStartsTheNotesAfterTheLead_ByTheClock()
    {
        var (engine, clock, output) = NewEngine();

        engine.Play(Song(60, 62), 0);
        Assert.Equal(16, output.Sent.Count(word => word == "cc 121=0" || word.StartsWith("cc 121=0 ch", StringComparison.Ordinal)));
        Assert.Empty(output.Take());
        PumpAt(engine, clock, 1000 + PlaybackEngine.LeadMilliseconds - 1);
        Assert.Empty(output.Take());
        PumpAt(engine, clock, 1010);
        Assert.Equal(["program 25", "on 60"], output.Take());
        PumpAt(engine, clock, 1510);
        Assert.Equal(["off 60", "on 62"], output.Take());
        Assert.Equal(500, engine.Position, 3);
        Assert.True(engine.IsPlaying);
    }

    [Fact]
    public void Play_FromTheMiddle_SendsTheInstrumentFirst_AndNotTheNoteThatStartedBefore()
    {
        var (engine, clock, output) = NewEngine();

        engine.Play(Song(60, 62, 64), 700);

        Assert.Equal(["program 25"], output.Take());
        PumpAt(engine, clock, 1010 + 299);
        Assert.Empty(output.Take());
        PumpAt(engine, clock, 1010 + 300);
        Assert.Equal(["on 64"], output.Take());
    }

    [Fact]
    public void Stop_EndsTheSoundingNotes_AndRemembersWhereItStopped()
    {
        var (engine, clock, output) = NewEngine();
        engine.Play(Song(60, 62), 0);
        PumpAt(engine, clock, 1100);
        output.Take();

        engine.Stop();

        Assert.Contains("off 60", output.Sent);
        Assert.Equal(16, output.Sent.Count(word => word.StartsWith("cc 121", StringComparison.Ordinal)));
        Assert.Equal(16, output.Sent.Count(word => word.StartsWith("cc 123", StringComparison.Ordinal)));
        Assert.False(engine.IsPlaying);
        Assert.Equal(100 - PlaybackEngine.LeadMilliseconds, engine.Position, 3);
    }

    [Fact]
    public void TheSong_EndsOneAndAHalfSecondsAfterItsLastMessage_AndSaysSoOnce()
    {
        var (engine, clock, _) = NewEngine();
        int finished = 0;
        engine.Finished += () => finished++;
        engine.Play(Song(60), 0);

        PumpAt(engine, clock, 1010 + 400 + PlaybackEngine.TailMilliseconds - 1);
        Assert.Equal(0, finished);
        PumpAt(engine, clock, 1010 + 400 + PlaybackEngine.TailMilliseconds);
        PumpAt(engine, clock, 9000);

        Assert.Equal(1, finished);
        Assert.False(engine.IsPlaying);
        Assert.Equal(400, engine.Position, 3);
    }

    [Fact]
    public void ALatePump_SkipsTheNotesWhoseTimeHasPassed_ButEndsTheOnesThatSound()
    {
        var (engine, clock, output) = NewEngine();
        engine.Play(Song(60, 62, 64, 65), 0);
        PumpAt(engine, clock, 1010);
        output.Take();

        PumpAt(engine, clock, 1010 + 1600);

        Assert.Equal(["off 60", "on 65"], output.Take());
    }

    [Fact]
    public void Speed_IsKeptBetween50And150Percent_AndSlowsTheClockWithoutAJump()
    {
        var (engine, clock, output) = NewEngine();
        engine.Play(Song(60, 62), 0);
        PumpAt(engine, clock, 1010);
        PumpAt(engine, clock, 1010 + 250);
        output.Take();

        engine.SetSpeed(10);
        Assert.Equal(PlaybackEngine.SlowestSpeedPercent, engine.SpeedPercent);
        PumpAt(engine, clock, 1260 + 499);
        Assert.Equal(["off 60"], output.Take());
        PumpAt(engine, clock, 1260 + 500);
        Assert.Equal(["on 62"], output.Take());
        engine.SetSpeed(400);
        Assert.Equal(PlaybackEngine.FastestSpeedPercent, engine.SpeedPercent);
    }

    [Fact]
    public void ALoop_GoesBackToItsStart_EndingTheSoundingNotes()
    {
        var (engine, clock, output) = NewEngine();
        engine.SetLoop(0, 1000);
        engine.Play(Song(60, 62, 64), 0);
        PumpAt(engine, clock, 1010 + 600);
        output.Take();

        PumpAt(engine, clock, 1010 + 1000);

        Assert.Equal(["off 62", "program 25", "on 60"], output.Take());
        Assert.Equal(0, engine.Position, 3);
        PumpAt(engine, clock, 1010 + 1500);
        Assert.Equal(["off 60", "on 62"], output.Take());
    }

    [Fact]
    public void ARange_StopsItsNotesAtItsEnd_AndEndsATailLater()
    {
        var (engine, clock, output) = NewEngine();
        bool finished = false;
        engine.Finished += () => finished = true;
        engine.Play(Song(60, 62, 64), 0, until: 700);
        PumpAt(engine, clock, 1010 + 600);
        output.Take();

        PumpAt(engine, clock, 1010 + 700);
        Assert.Equal(["off 62"], output.Take());
        PumpAt(engine, clock, 1010 + 1200);
        Assert.Empty(output.Take());
        PumpAt(engine, clock, 1010 + 700 + PlaybackEngine.TailMilliseconds);

        Assert.True(finished);
        Assert.Equal(700, engine.Position, 3);
    }

    [Fact]
    public void AStartAFractionOfAMicrosecondAfterANoteOn_StillPlaysThatNote()
    {
        var (engine, clock, output) = NewEngine();
        engine.Play(Song(60, 62, 64), 500.0003);
        PumpAt(engine, clock, 1010);

        Assert.Contains("on 62", output.Take());
    }

    [Fact]
    public void ALoopStartAFractionOfAMicrosecondAfterANoteOn_PlaysThatNoteAtEveryRound()
    {
        var (engine, clock, output) = NewEngine();
        engine.SetLoop(500.0003, 1200);
        engine.Play(NotesOnly(60, 62, 64), 500.0003);
        PumpAt(engine, clock, 1010 + 600);
        output.Take();

        PumpAt(engine, clock, 1010 + 700);

        Assert.Contains("on 62", output.Take());
    }

    [Fact]
    public void ARangeEndingJustBeforeANoteOn_DoesNotSendThatNoteOn()
    {
        var (engine, clock, output) = NewEngine();
        engine.Play(Song(60, 62, 64), 0, until: 500);
        PumpAt(engine, clock, 1010 + 450);
        output.Take();

        PumpAt(engine, clock, 1010 + 500);

        Assert.DoesNotContain("on 62", output.Take());
    }

    [Fact]
    public void ARangeEndingAFractionOfAMillisecondBeforeANoteOn_DoesNotSendThatNoteOn()
    {
        var (engine, clock, output) = NewEngine();
        engine.Play(Song(60, 62, 64), 0, until: 500.4);
        PumpAt(engine, clock, 1010 + 450);
        output.Take();

        PumpAt(engine, clock, 1010 + 501);

        Assert.DoesNotContain("on 62", output.Take());
    }

    [Fact]
    public void ALoopEndingAFractionOfAMillisecondBeforeANoteOn_DoesNotSendThatNoteOnInThatRound()
    {
        var (engine, clock, output) = NewEngine();
        engine.SetLoop(0, 500.4);
        engine.Play(NotesOnly(60, 62, 64), 0);
        PumpAt(engine, clock, 1010 + 450);
        output.Take();

        PumpAt(engine, clock, 1010 + 501);

        Assert.DoesNotContain("on 62", output.Take());
    }

    [Fact]
    public void SilentChunks_LeaveTheirNotesOut_AndAMuteWhilePlayingEndsTheirSoundingNotes()
    {
        var (engine, clock, output) = NewEngine();
        engine.Play(Song(60, 62, 64), 0);
        PumpAt(engine, clock, 1010);
        output.Take();

        engine.SetSilentChunks([0]);
        Assert.Equal(["off 60"], output.Take());
        PumpAt(engine, clock, 1510);
        Assert.Empty(output.Take());
        engine.SetSilentChunks([]);
        PumpAt(engine, clock, 2010);
        Assert.Equal(["on 64"], output.Take());
    }

    [Fact]
    public void ACountIn_ClicksABarFirst_ThenTheSongStartsWhereThePositionWaited()
    {
        var (engine, clock, output) = NewEngine();
        var countIn = ClickTrack.CountInBefore([new PlayedBar(0, 2000, 4, 4)], 0)!;

        engine.Play(Song(60, 62), 500, countIn: countIn);
        output.Take();
        PumpAt(engine, clock, 1010);
        Assert.Equal(["on 76 ch9"], output.Take());
        Assert.Equal(500, engine.Position, 3);
        PumpAt(engine, clock, 1010 + 1500);
        Assert.Equal(["off 76 ch9", "on 77 ch9"], output.Take());
        PumpAt(engine, clock, 1010 + 2000);
        Assert.Equal(["off 77 ch9", "on 62"], output.Take());
    }

    [Fact]
    public void ACountInFromTheMiddleOfABar_ClicksTheSongsOwnBeats_WithTheHighClickOnTheRealFirstBeat()
    {
        var bars = new[] { new PlayedBar(0, 2000, 4, 4), new PlayedBar(2000, 4000, 4, 4) };

        var countIn = ClickTrack.CountInBefore(bars, 2750)!;

        var onsets = countIn.Clicks.Where(click => click.IsNoteOn).ToList();
        Assert.Equal(2000, countIn.LengthMilliseconds);
        Assert.Equal([250, 750, 1250, 1750], onsets.Select(click => click.Milliseconds));
        Assert.Equal([77, 77, 76, 77], onsets.Select(click => (int)click.Data1));
        Assert.Equal(4, countIn.Clicks.Count(click => click.IsNoteOff));
    }

    [Fact]
    public void ACountIn_FallsOnTheMetronomeClicks_WhateverTheStart()
    {
        var bars = new[] { new PlayedBar(0, 2000, 4, 4), new PlayedBar(2000, 4000, 4, 4) };
        double start = 2750;
        var metronome = ClickTrack.For(bars).Where(click => click.IsNoteOn).Select(click => click.Milliseconds).ToList();

        var countIn = ClickTrack.CountInBefore(bars, start)!;

        foreach (var click in countIn.Clicks.Where(click => click.IsNoteOn))
        {
            Assert.Contains(start - countIn.LengthMilliseconds + click.Milliseconds, metronome);
        }
    }

    [Fact]
    public void ACountInAtTheFirstBar_CarriesItsMeterBack_AndAPickupUsesTheNextFullBar()
    {
        // The pickup is beat 4 of its bar, so the count is 4 1 2 3.
        var pickup = new[] { new PlayedBar(0, 500, 4, 4, 500, LeadMilliseconds: 1500), new PlayedBar(500, 2500, 4, 4, 500) };

        var countIn = ClickTrack.CountInBefore(pickup, 0)!;

        Assert.Equal(2000, countIn.LengthMilliseconds);
        Assert.Equal([0, 500, 1000, 1500], countIn.Clicks.Where(click => click.IsNoteOn).Select(click => click.Milliseconds));
        Assert.Equal([77, 76, 77, 77], countIn.Clicks.Where(click => click.IsNoteOn).Select(click => (int)click.Data1));
    }

    // Bar 1 and bar 2 of different tempo or meter; the count-in of a start at bar 2 has bar 2's beats.
    [Theory]
    [InlineData(4, 4, 1000, 4, 4, 333, 1, 4)]
    [InlineData(4, 4, 333, 4, 4, 1000, 1, 4)]
    [InlineData(4, 4, 500, 7, 8, 250, 1, 7)]
    [InlineData(3, 4, 500, 4, 4, 500, 1, 4)]
    [InlineData(4, 4, 1000, 4, 4, 333, 2, 8)]
    public void ACountInAtAChange_CountsTheNewBar(int firstBeats, int firstUnit, double firstBeat, int beats, int unit, double beat, int countInBars, int clicks)
    {
        double start = firstBeats * firstBeat;
        var bars = new[] { new PlayedBar(0, start, firstBeats, firstUnit), new PlayedBar(start, start + (beats * beat), beats, unit) };

        var countIn = ClickTrack.CountInBefore(bars, start, countInBars: countInBars)!;

        var onsets = countIn.Clicks.Where(click => click.IsNoteOn).ToList();
        Assert.Equal(clicks, onsets.Count);
        Assert.All(onsets.Select((click, index) => (click.Milliseconds, index)), one => Assert.Equal(one.index * beat, one.Milliseconds, 3));
        Assert.Equal(76, (int)onsets[0].Data1);
        Assert.Equal(countInBars * beats * beat, countIn.LengthMilliseconds, 3);
    }

    [Fact]
    public void ACountInFromTheMiddleOfTheFirstBarAfterAChange_KeepsItsPartOfTheBar_AndCarriesItsBeatsBack()
    {
        var bars = new[] { new PlayedBar(0, 4000, 4, 4), new PlayedBar(4000, 6000, 4, 4) };

        var countIn = ClickTrack.CountInBefore(bars, 4750)!;

        var onsets = countIn.Clicks.Where(click => click.IsNoteOn).ToList();
        Assert.Equal([250, 750, 1250, 1750], onsets.Select(click => click.Milliseconds));
        Assert.Equal([77, 77, 76, 77], onsets.Select(click => (int)click.Data1));
    }

    [Fact]
    public void AShortBar_ClicksOnlyItsRealBeats()
    {
        var clicks = ClickTrack.For([new PlayedBar(0, 1000, 4, 4, 500)]);

        Assert.Equal([0, 500], clicks.Where(click => click.IsNoteOn).Select(click => click.Milliseconds));
    }

    [Fact]
    public void ACountInFromTheMiddleOfABar_SendsItsClicksOnTheSongsBeats()
    {
        var (engine, clock, output) = NewEngine();
        var countIn = ClickTrack.CountInBefore([new PlayedBar(0, 2000, 4, 4)], 750);

        engine.Play(Song(60, 62), 750, countIn: countIn);
        output.Take();
        PumpAt(engine, clock, 1010 + 250);
        Assert.Equal(["on 77 ch9"], output.Take());
        PumpAt(engine, clock, 1010 + 1250);
        Assert.Contains("on 76 ch9", output.Take());
        Assert.Equal(750, engine.Position, 3);
    }

    [Fact]
    public void HeardSongTime_IsBeforeTheStartDuringACountIn_WherePositionStaysAtTheStart()
    {
        var (engine, clock, _) = NewEngine();
        var countIn = ClickTrack.CountInBefore([new PlayedBar(0, 2000, 4, 4)], 0)!;

        engine.Play(Song(60, 62), 500, countIn: countIn);
        PumpAt(engine, clock, 2010);
        Assert.Equal(500, engine.Position, 3);
        Assert.Equal(-500, engine.HeardSongTime, 3);

        PumpAt(engine, clock, 3010 + 100);
        Assert.Equal(600, engine.HeardSongTime, 3);
    }

    [Fact]
    public void Clicks_FallOnEveryBeatOfTheTimeSignature_TheFirstHigher_AndTheMetronomeCanJoinWhilePlaying()
    {
        var clicks = ClickTrack.For([new PlayedBar(0, 3000, 6, 8), new PlayedBar(3000, 4000, 2, 4)]);
        var (engine, clock, output) = NewEngine();

        Assert.Equal([0, 500, 1000, 1500, 2000, 2500, 3000, 3500], clicks.Where(click => click.IsNoteOn).Select(click => click.Milliseconds));
        Assert.Equal([76, 77, 77, 77, 77, 77, 76, 77], clicks.Where(click => click.IsNoteOn).Select(click => (int)click.Data1));
        Assert.All(clicks, click => Assert.Equal((ClickTrack.ClickChunk, ClickTrack.DrumChannel), (click.Chunk, click.Channel)));
        engine.Play(Song(60, 62), 0);
        PumpAt(engine, clock, 1010);
        PumpAt(engine, clock, 1100);
        output.Take();
        engine.ChangeTimeline(Song(60, 62).With(clicks));
        PumpAt(engine, clock, 1510);
        // The clicks join on the drum channel, which is set to full before them.
        Assert.Equal(["cc 7=127 ch9", "off 60", "on 62", "on 77 ch9"], output.Take());
    }

    [Fact]
    public void EachTrackOfASong_PlaysFromItsOwnChunk_AfterTheTempoTrack()
    {
        var timeline = SoundTimeline.From(MidiWriter.ToBytes(TestSongs.FromAlphaTex(
            "\\track \"A\" :4 1.6 1.6 1.6 1.6 | \\track \"B\" :1 r | \\track \"C\" :4 2.5 2.5 2.5 2.5 |")));

        Assert.Equal([PlaybackMix.ChunkOf(0), PlaybackMix.ChunkOf(2)], timeline.Events.Where(message => message.IsNoteOn).Select(message => message.Chunk).Distinct().Order());
    }

    [Fact]
    public void Position_IsMovedBackByTheOutputDelay_AndSeekGoesOnFromTheNewPlace()
    {
        var (engine, clock, output) = NewEngine();
        engine.OutputDelayMilliseconds = 40;
        engine.Play(Song(60, 62, 64), 0);
        PumpAt(engine, clock, 1010);
        PumpAt(engine, clock, 1010 + 300);
        Assert.Equal(260, engine.Position, 3);
        output.Take();

        engine.Seek(1000);
        Assert.Equal(["off 60", "program 25"], output.Take());
        PumpAt(engine, clock, 1325 + PlaybackEngine.LeadMilliseconds);
        Assert.Equal(["on 64"], output.Take());
    }

    [Fact]
    public void Stop_WithAnOutputThatIsNotOpen_SendsNothing_SoItIsNotOpened()
    {
        var output = new SentList { IsOpen = false };
        var engine = new PlaybackEngine(output, new HandClock());

        engine.Stop();
        engine.Play(Song(60), 0);
        engine.Stop();

        Assert.Empty(output.Sent);
    }

    [Fact]
    public void Stop_WithAnOpenOutput_StillEndsEveryNoteAndResetsEveryChannel()
    {
        const int Channels = 16;
        var output = new SentList();
        var engine = new PlaybackEngine(output, new HandClock());

        engine.Stop();

        Assert.Equal(Channels, output.Sent.Count(word => word.StartsWith("cc 123", StringComparison.Ordinal)));
        Assert.Equal(Channels, output.Sent.Count(word => word.StartsWith("cc 121", StringComparison.Ordinal)));
    }


    [Fact]
    public void ALoop_TakesTheSongTimeOfItsEnds_AtAnySpeed()
    {
        var (engine, clock, output) = NewEngine();
        engine.SetSpeed(50);
        engine.SetLoop(0, 1000);
        engine.Play(NotesOnly(60, 62, 64), 0);
        PumpAt(engine, clock, 1010 + 1900);
        output.Sent.Clear();

        PumpAt(engine, clock, 1010 + 2000);

        Assert.Contains("on 60", output.Take());
        Assert.DoesNotContain("on 64", output.Sent);
    }

    [Fact]
    public void ASpeedTrainer_MakesEachRoundOfTheLoopFiveFasterUpToTheTop_AndGoesOnThere()
    {
        var (engine, clock, output) = NewEngine();
        engine.SetSpeed(90);
        engine.SetLoop(0, 1000);
        engine.SetSpeedTrainer(new SpeedTrainer(90, 100));
        engine.Play(NotesOnly(60, 62, 64), 0);
        double wrap = 1010 + (1000 / 0.9);

        PumpAt(engine, clock, wrap + 1);
        Assert.Equal(95, engine.SpeedPercent);
        wrap += 1000 / 0.95;
        PumpAt(engine, clock, wrap + 1);
        Assert.Equal(100, engine.SpeedPercent);
        wrap += 1000;
        PumpAt(engine, clock, wrap + 1);

        Assert.Equal(100, engine.SpeedPercent);
        Assert.True(engine.IsPlaying);
    }

    [Fact]
    public void ASpeedChosenByHand_EndsTheSpeedTrainer()
    {
        var (engine, clock, _) = NewEngine();
        engine.SetLoop(0, 1000);
        engine.SetSpeedTrainer(new SpeedTrainer(90, 100));
        engine.SetSpeed(80);
        engine.Play(NotesOnly(60, 62, 64), 0);

        PumpAt(engine, clock, 1010 + (1000 / 0.8) + 1);

        Assert.Equal(80, engine.SpeedPercent);
    }

    private static void PumpEvery10(PlaybackEngine engine, HandClock clock, double until)
    {
        while (clock.Milliseconds < until)
        {
            PumpAt(engine, clock, clock.Milliseconds + 10);
        }
    }

    [Theory]
    [InlineData(100, 2400)]
    [InlineData(50, 1400)]
    public void ALoopThatEndsLongAfterTheLastSound_GoesRound(int speedPercent, double loopEnd)
    {
        var (engine, clock, output) = NewEngine();
        engine.SetSpeed(speedPercent);
        engine.SetLoop(0, loopEnd);
        engine.Play(Song(60), 0);

        PumpEvery10(engine, clock, 1000 + (2.5 * loopEnd * 100 / speedPercent));

        Assert.True(engine.IsPlaying);
        Assert.Equal(3, output.Sent.Count(word => word == "on 60"));
    }

    [Fact]
    public void ALoopWithASpeedTrainer_ThatEndsInARest_GoesRound()
    {
        var (engine, clock, output) = NewEngine();
        engine.SetSpeed(50);
        engine.SetLoop(0, 2400);
        engine.SetSpeedTrainer(new SpeedTrainer(50, 100));
        engine.Play(Song(60), 0);

        PumpEvery10(engine, clock, 1000 + 12000);

        Assert.True(engine.IsPlaying);
        Assert.True(output.Sent.Count(word => word == "on 60") >= 3);
    }

    [Fact]
    public void ALoopOverASongWithoutNotes_GoesRound()
    {
        var (engine, clock, _) = NewEngine();
        engine.SetLoop(0, 8000);
        engine.Play(Song(), 0);

        PumpEvery10(engine, clock, 1000 + 20000);

        Assert.True(engine.IsPlaying);
        Assert.InRange(engine.Position, 0, 8000);
    }

    [Fact]
    public void APlay_GoesOnToTheEndOfTheMusic_ThenEnds()
    {
        var (engine, clock, _) = NewEngine();
        engine.Play(Song(60), 0, endOfMusic: 4000);

        PumpEvery10(engine, clock, 1000 + 3900);
        Assert.True(engine.IsPlaying);
        Assert.InRange(engine.Position, 3800, 3900);

        PumpEvery10(engine, clock, 1000 + 6000);
        Assert.False(engine.IsPlaying);
        Assert.Equal(4000, engine.Position);
    }

    [Fact]
    public void ARangeThatEndsInARest_EndsAtItsEnd()
    {
        var (engine, clock, _) = NewEngine();
        engine.Play(Song(60), 0, 2000, endOfMusic: 8000);

        PumpEvery10(engine, clock, 1000 + 3400);
        Assert.True(engine.IsPlaying);
        PumpEvery10(engine, clock, 1000 + 3700);

        Assert.False(engine.IsPlaying);
        Assert.Equal(2000, engine.Position);
    }

    [Fact]
    public void ARecordingPlayOverAnEmptySong_RunsUntilItIsStopped()
    {
        var (engine, clock, _) = NewEngine();
        engine.Play(Song(), 0);
        engine.SetRunsUntilStopped(true);

        PumpEvery10(engine, clock, 1000 + 10000);

        Assert.True(engine.IsPlaying);
        Assert.InRange(engine.Position, 9900, 10000);

        // The take ended (the speed changed) and the sound goes on: it ends like any other play again.
        engine.SetRunsUntilStopped(false);
        PumpEvery10(engine, clock, clock.Milliseconds + 100);
        Assert.False(engine.IsPlaying);
    }

    private static (PlaybackEngine Engine, HandClock Clock, SentList Output) DelayedLoop(double loopEnd, double delayMilliseconds)
    {
        var (engine, clock, output) = NewEngine();
        engine.OutputDelayMilliseconds = delayMilliseconds;
        engine.SetLoop(0, loopEnd);
        engine.Play(Song(60, 62), 0);
        return (engine, clock, output);
    }

    [Fact]
    public void ADelayedOutput_AfterTheLoopWentRound_ShowsTheEndOfTheRoundThatIsStillHeard()
    {
        var (engine, clock, _) = DelayedLoop(1000, 200);
        PumpAt(engine, clock, 1010);

        PumpAt(engine, clock, 2060);
        Assert.Equal(850, engine.Position, 1.0);
        Assert.Equal(850, engine.HeardSongTime, 1.0);
        PumpAt(engine, clock, 2210);
        Assert.Equal(0, engine.Position, 1.0);
    }

    [Fact]
    public void Stop_WhileTheRoundBeforeIsStillHeard_KeepsThatPlace()
    {
        var (engine, clock, _) = DelayedLoop(1000, 200);
        PumpAt(engine, clock, 2060);

        engine.Stop();

        Assert.Equal(850, engine.Position, 1.0);
    }

    [Fact]
    public void ADelayedOutput_WithAFasterNextRound_GoesOnFromThereAtThatSpeed()
    {
        var (engine, clock, _) = NewEngine();
        engine.OutputDelayMilliseconds = 200;
        engine.SetLoop(0, 1000);
        engine.SetSpeedTrainer(new SpeedTrainer(100, 120));
        engine.Play(Song(60, 62), 0);

        PumpAt(engine, clock, 2060);
        Assert.Equal(850, engine.Position, 1.0);
        PumpAt(engine, clock, 2410);
        Assert.Equal(210, engine.Position, 1.0);
    }

    [Fact]
    public void ADelayLongerThanTheLoop_KeepsThePlaceInsideTheLoop()
    {
        var (engine, clock, _) = DelayedLoop(60, 300);

        for (double now = 1010; now < 1500; now += 10)
        {
            PumpAt(engine, clock, now);
            Assert.InRange(engine.Position, 0, 60);
        }
    }

    /// <summary>An engine and a keyboard piano on one output and one channel, wired as the app wires them.</summary>
    private static (PlaybackEngine Engine, HandClock Clock, SentList Output, LiveKeyPlayer Keys) NewEngineWithKeys()
    {
        var (engine, clock, output) = NewEngine();
        var keys = new LiveKeyPlayer(output, () => true);
        engine.IsKeyHeld = keys.IsKeyHeld;
        engine.IsAnythingHeld = keys.IsAnythingHeld;
        engine.IsPedalDown = keys.IsPedalDown;
        return (engine, clock, output, keys);
    }

    private static readonly LiveVoice KeyboardVoice = new(Channel: 0, Program: 25, IsDrums: false);

    [Fact]
    public void Stop_LeavesAKeyThePersonHoldsSounding_AndClearsTheOtherChannels()
    {
        var (engine, clock, output, keys) = NewEngineWithKeys();
        keys.Play(MidiInputEvent.NoteOn(60, 90, 0), KeyboardVoice);
        engine.Play(Song(60), 0);
        PumpAt(engine, clock, 1010);
        output.Sent.Clear();

        engine.Stop();

        Assert.DoesNotContain("off 60", output.Sent);
        Assert.DoesNotContain("cc 123=0", output.Sent);
        Assert.DoesNotContain("cc 121=0", output.Sent);
        Assert.Contains("other E0", output.Sent);
        Assert.Contains("cc 123=0 ch1", output.Sent);
        Assert.Contains("cc 121=0 ch1", output.Sent);
    }

    [Fact]
    public void TheEndOfTheSong_DoesNotClearTheChannelThePersonPlaysOn()
    {
        var (engine, clock, output, keys) = NewEngineWithKeys();
        keys.Play(MidiInputEvent.NoteOn(72, 90, 0), KeyboardVoice);
        engine.Play(Song(60), 0);
        output.Sent.Clear();

        for (double now = 1010; now < 4000; now += 100)
        {
            PumpAt(engine, clock, now);
        }

        Assert.False(engine.IsPlaying);
        Assert.DoesNotContain("cc 123=0", output.Sent);
        Assert.DoesNotContain("cc 121=0", output.Sent);
    }

    [Fact]
    public void ThePedalThePersonHoldsDown_StaysDownThroughAPlayAndAStop()
    {
        var (engine, clock, output, keys) = NewEngineWithKeys();
        keys.Play(PedalEvents.Down(0), KeyboardVoice);
        output.Sent.Clear();
        var chunk = new Dry.TrackChunk(new Dry.ControlChangeEvent((SevenBitNumber)64, (SevenBitNumber)0));
        chunk.Events.Add(new Dry.NoteOnEvent((SevenBitNumber)60, (SevenBitNumber)100) { DeltaTime = 960 });
        chunk.Events.Add(new Dry.NoteOffEvent((SevenBitNumber)60, (SevenBitNumber)0) { DeltaTime = 384 });
        using var stream = new MemoryStream();
        new Dry.MidiFile(chunk) { TimeDivision = new Dry.TicksPerQuarterNoteTimeDivision(TicksPerQuarter) }.Write(stream);

        engine.Play(SoundTimeline.From(stream.ToArray()), 700);
        PumpAt(engine, clock, 1100);
        engine.Stop();

        Assert.DoesNotContain("cc 64=0", output.Sent);
        Assert.Contains("cc 64=127", output.Sent);
    }

    [Fact]
    public void ALoopJump_SetsBackTheBendOfAChannelWithAHeldKey_WithoutResettingIt()
    {
        var (engine, clock, output, keys) = NewEngineWithKeys();
        keys.Play(MidiInputEvent.NoteOn(72, 90, 0), KeyboardVoice);
        engine.SetLoop(0, 1000);
        engine.Play(Song(60, 62), 0);
        PumpAt(engine, clock, 1610);
        output.Sent.Clear();

        PumpAt(engine, clock, 2020);

        Assert.Contains("other E0", output.Sent);
        Assert.DoesNotContain("cc 121=0", output.Sent);
        Assert.Contains("cc 121=0 ch1", output.Sent);
    }
}
