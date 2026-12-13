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

    [Fact]
    public void Report_CountsTheNotesSent_TheLateOnesSkipped_AndTheLatestNoteThatWentOut()
    {
        var (engine, clock, _) = NewEngine();
        engine.Play(Song(60, 62, 64), 0);

        PumpAt(engine, clock, 1025);
        PumpAt(engine, clock, 1525 + 80);
        PumpAt(engine, clock, 2025 + 500 + 250);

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
        PumpAt(engine, clock, 1025);
        Assert.Equal(["program 25", "on 60"], output.Take());
        PumpAt(engine, clock, 1525);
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
        PumpAt(engine, clock, 1025 + 299);
        Assert.Empty(output.Take());
        PumpAt(engine, clock, 1025 + 300);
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
        Assert.Equal(75, engine.Position, 3);
    }

    [Fact]
    public void TheSong_EndsOneAndAHalfSecondsAfterItsLastMessage_AndSaysSoOnce()
    {
        var (engine, clock, _) = NewEngine();
        int finished = 0;
        engine.Finished += () => finished++;
        engine.Play(Song(60), 0);

        PumpAt(engine, clock, 1025 + 400 + PlaybackEngine.TailMilliseconds - 1);
        Assert.Equal(0, finished);
        PumpAt(engine, clock, 1025 + 400 + PlaybackEngine.TailMilliseconds);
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
        PumpAt(engine, clock, 1025);
        output.Take();

        PumpAt(engine, clock, 1025 + 1600);

        Assert.Equal(["off 60", "on 65"], output.Take());
    }

    [Fact]
    public void Speed_IsKeptBetween50And150Percent_AndSlowsTheClockWithoutAJump()
    {
        var (engine, clock, output) = NewEngine();
        engine.Play(Song(60, 62), 0);
        PumpAt(engine, clock, 1025);
        PumpAt(engine, clock, 1025 + 250);
        output.Take();

        engine.SetSpeed(10);
        Assert.Equal(PlaybackEngine.SlowestSpeedPercent, engine.SpeedPercent);
        PumpAt(engine, clock, 1275 + 499);
        Assert.Equal(["off 60"], output.Take());
        PumpAt(engine, clock, 1275 + 500);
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
        PumpAt(engine, clock, 1025 + 600);
        output.Take();

        PumpAt(engine, clock, 1025 + 1000);

        Assert.Equal(["off 62", "program 25", "on 60"], output.Take());
        Assert.Equal(0, engine.Position, 3);
        PumpAt(engine, clock, 1025 + 1500);
        Assert.Equal(["off 60", "on 62"], output.Take());
    }

    [Fact]
    public void ARange_StopsItsNotesAtItsEnd_AndEndsATailLater()
    {
        var (engine, clock, output) = NewEngine();
        bool finished = false;
        engine.Finished += () => finished = true;
        engine.Play(Song(60, 62, 64), 0, until: 700);
        PumpAt(engine, clock, 1025 + 600);
        output.Take();

        PumpAt(engine, clock, 1025 + 700);
        Assert.Equal(["off 62"], output.Take());
        PumpAt(engine, clock, 1025 + 1200);
        Assert.Empty(output.Take());
        PumpAt(engine, clock, 1025 + 700 + PlaybackEngine.TailMilliseconds);

        Assert.True(finished);
        Assert.Equal(700, engine.Position, 3);
    }

    [Fact]
    public void SilentChunks_LeaveTheirNotesOut_AndAMuteWhilePlayingEndsTheirSoundingNotes()
    {
        var (engine, clock, output) = NewEngine();
        engine.Play(Song(60, 62, 64), 0);
        PumpAt(engine, clock, 1025);
        output.Take();

        engine.SetSilentChunks([0]);
        Assert.Equal(["off 60"], output.Take());
        PumpAt(engine, clock, 1525);
        Assert.Empty(output.Take());
        engine.SetSilentChunks([]);
        PumpAt(engine, clock, 2025);
        Assert.Equal(["on 64"], output.Take());
    }

    [Fact]
    public void ACountIn_ClicksABarFirst_ThenTheSongStartsWhereThePositionWaited()
    {
        var (engine, clock, output) = NewEngine();
        var countIn = ClickTrack.CountInFor(new PlayedBar(0, 2000, 4, 4));

        engine.Play(Song(60, 62), 500, countIn: countIn);
        output.Take();
        PumpAt(engine, clock, 1025);
        Assert.Equal(["on 76 ch9"], output.Take());
        Assert.Equal(500, engine.Position, 3);
        PumpAt(engine, clock, 1025 + 1500);
        Assert.Equal(["off 76 ch9", "on 77 ch9"], output.Take());
        PumpAt(engine, clock, 1025 + 2000);
        Assert.Equal(["off 77 ch9", "on 62"], output.Take());
    }

    [Fact]
    public void HeardSongTime_IsBeforeTheStartDuringACountIn_WherePositionStaysAtTheStart()
    {
        var (engine, clock, _) = NewEngine();
        var countIn = ClickTrack.CountInFor(new PlayedBar(0, 2000, 4, 4));

        engine.Play(Song(60, 62), 500, countIn: countIn);
        PumpAt(engine, clock, 2025);
        Assert.Equal(500, engine.Position, 3);
        Assert.Equal(-500, engine.HeardSongTime, 3);

        PumpAt(engine, clock, 3025 + 100);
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
        PumpAt(engine, clock, 1025);
        PumpAt(engine, clock, 1100);
        output.Take();
        engine.ChangeTimeline(Song(60, 62).With(clicks));
        PumpAt(engine, clock, 1525);
        Assert.Equal(["off 60", "on 62", "on 77 ch9"], output.Take());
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
        PumpAt(engine, clock, 1025);
        PumpAt(engine, clock, 1025 + 300);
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
}
