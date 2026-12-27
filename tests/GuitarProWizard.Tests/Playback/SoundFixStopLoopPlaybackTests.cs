using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Playback;
using Melanchall.DryWetMidi.Common;
using Xunit.Abstractions;
using Dry = Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.Playback;

/// <summary>
/// SS-REL-260-SOUND-B: Stop all sound, the loop drag (L03-006) and the playback findings of audit lane X18, measured on the messages the real engine and tools send to
/// the sound output (the <see cref="SoundProbe"/>), on generated songs. Each test prints its measured value as "SOUND-FIX id: value".
/// </summary>
public sealed class SoundFixStopLoopPlaybackTests(ITestOutputHelper output)
{
    private const int ChannelCount = 16;
    private const int AllNotesOff = 123;
    private const int Sustain = 64;
    private const double BarMilliseconds = 2000;
    private const double QuarterMilliseconds = 500;

    /// <summary>Quarter notes at 120 (one every 500 ms), four to a bar, from alphaTab's own MIDI generator.</summary>
    private static byte[] QuarterSong(int bars)
    {
        string oneBar = ":4 0.6 1.6 2.6 3.6";
        string notes = string.Join(" | ", Enumerable.Range(0, bars).Select(_ => oneBar));
        return MidiWriter.ToBytes(TestSongs.FromAlphaTex($"\\title \"T\" \\tempo 120 \\ts 4 4 . {notes} |"));
    }

    private static (SoundProbe Probe, PlaybackEngine Engine) NewProbe()
    {
        var probe = new SoundProbe();
        return (probe, new PlaybackEngine(probe, probe));
    }

    // ----- Stop all sound (QA-L14-006) -----

    /// <summary>Notes held on three channels (a guitar, a bass and the drums) for 8 seconds.</summary>
    private static SoundTimeline HeldOnThreeChannels()
    {
        var chunk = new Dry.TrackChunk();
        foreach (int channel in new[] { 0, 1, 9 })
        {
            chunk.Events.Add(new Dry.NoteOnEvent((SevenBitNumber)(50 + channel), (SevenBitNumber)100) { Channel = (FourBitNumber)channel });
        }

        chunk.Events.Add(new Dry.NoteOffEvent((SevenBitNumber)50, (SevenBitNumber)0) { Channel = (FourBitNumber)0, DeltaTime = 15360 });
        chunk.Events.Add(new Dry.NoteOffEvent((SevenBitNumber)51, (SevenBitNumber)0) { Channel = (FourBitNumber)1 });
        chunk.Events.Add(new Dry.NoteOffEvent((SevenBitNumber)59, (SevenBitNumber)0) { Channel = (FourBitNumber)9 });
        using var stream = new MemoryStream();
        new Dry.MidiFile(chunk) { TimeDivision = new Dry.TicksPerQuarterNoteTimeDivision(960) }.Write(stream);
        return SoundTimeline.From(stream.ToArray());
    }

    private static void StopAllSound(PlaybackEngine engine, LiveKeyPlayer live, SoundProbe probe)
    {
        // What EditorViewModel does for Stop all sound: the engine's own stop, the MIDI keyboard's keys and pedal let go (MidiInputHub.ReleaseAll),
        // and all notes off plus pedal up on every channel (SoundDevice.StopEverything).
        engine.Stop();
        live.ReleaseAll();
        foreach (int message in MidiLiveSound.StopEverything())
        {
            probe.Send(message);
        }
    }

    [Fact]
    public void StopAllSound_AfterAHeldNote_SendsAllNotesOffOnEveryChannel_AndLeavesNoNoteHanging()
    {
        var (probe, engine) = NewProbe();
        var live = new LiveKeyPlayer(probe, () => engine.IsPlaying);
        var keyboardVoice = new LiveVoice(Channel: 3, Program: 0, IsDrums: false);
        engine.Play(HeldOnThreeChannels(), 0);
        probe.Advance(1000, engine);
        live.Play(MidiInputEvent.NoteOn(64, 90, probe.Milliseconds), keyboardVoice);
        live.Play(MidiInputEvent.SustainOn(probe.Milliseconds), keyboardVoice);
        Assert.Equal(4, probe.MostNotesAtOnce());
        int before = probe.Messages.Count;
        double stopAt = probe.Milliseconds;

        StopAllSound(engine, live, probe);

        var after = probe.Messages.Skip(before).ToList();
        for (int channel = 0; channel < ChannelCount; channel++)
        {
            Assert.Contains(after, message => message.Channel == channel && message.IsController(AllNotesOff));
        }

        Assert.Contains(after, message => message.Channel == keyboardVoice.Channel && message.IsController(Sustain) && message.Data2 == 0);
        Assert.Equal(0, probe.HangingNotes());
        Assert.All(after, message => Assert.Equal(stopAt, message.Milliseconds));
        int noteOffs = after.Count(message => message.IsNoteOff);
        output.WriteLine($"SOUND-FIX L14-006 Stop all sound: 4 notes held on 4 channels, then all-notes-off sent on {ChannelCount} of {ChannelCount} channels, {noteOffs} note-offs, sustain pedal up, {probe.HangingNotes()} notes hanging, all {after.Count} messages in the same millisecond as the stop");
    }

    [Fact]
    public void StopAllSound_WithoutAnyPlayer_StillSilencesEveryChannel()
    {
        var (probe, engine) = NewProbe();
        var live = new LiveKeyPlayer(probe, () => engine.IsPlaying);

        StopAllSound(engine, live, probe);

        var allNotesOffChannels = probe.Messages.Where(message => message.IsController(AllNotesOff)).Select(message => message.Channel).Distinct().Count();
        var pedalUpChannels = probe.Messages.Where(message => message.IsController(Sustain) && message.Data2 == 0).Select(message => message.Channel).Distinct().Count();
        Assert.Equal(ChannelCount, allNotesOffChannels);
        Assert.Equal(ChannelCount, pedalUpChannels);
        output.WriteLine($"SOUND-FIX L14-006 Stop all sound with nothing playing: all-notes-off on {allNotesOffChannels} of {ChannelCount} channels, pedal up on {pedalUpChannels} of {ChannelCount}");
    }

    // ----- Loop drag (QA-L03-006) -----

    /// <summary>
    /// The results' practice player as MainViewModel drives it: a change of the marked bars while a part loops stops the sound and starts the loop again
    /// (RestartPlaying, from OnMarkedBarsChanged); the loop is the practice MIDI's own and the engine goes round it.
    /// </summary>
    private sealed class LoopingPart(byte[] midi, PlaybackEngine engine)
    {
        private BarRange? markedBars;

        public int Restarts { get; private set; }

        public BarRange? MarkedBars
        {
            get => markedBars;
            set
            {
                if (value == markedBars)
                {
                    return;
                }

                markedBars = value;
                if (engine.IsPlaying)
                {
                    Restarts++;
                }

                Restart();
            }
        }

        private void Restart()
        {
            engine.Stop();
            Assert.True(PracticePlayback.TryMake(midi, new PracticeRequest(FirstBar: markedBars?.FirstBar, LastBar: markedBars?.LastBar), out var result, out string problem), problem);
            var timeline = SoundTimeline.From(result!.Midi);
            double start = result.Loop?.Start.TotalMilliseconds ?? 0;
            engine.SetLoop(start, result.Loop?.End.TotalMilliseconds);
            engine.Play(timeline, start);
        }
    }

    /// <summary>A drag from bar 3 to bar 8 over a 12-bar part that loops bars 1 and 2: the mouse is over a new bar every 150 ms.</summary>
    private static (int Restarts, int ChannelResets) DragNewMark(bool marksOnlyWhenTheDragEnds)
    {
        var (probe, engine) = NewProbe();
        var part = new LoopingPart(QuarterSong(12), engine);
        part.MarkedBars = new BarRange(1, 2);
        probe.Advance(500, engine);
        int startedWith = part.Restarts;
        int messagesBefore = probe.Messages.Count;

        var marker = new BarMarker();
        var drag = new BarMarkDrag();
        for (int bar = 3; bar <= 8; bar++)
        {
            marker.Set(3, bar);
            if (marksOnlyWhenTheDragEnds)
            {
                drag.Move(marker.Range!);
            }
            else
            {
                part.MarkedBars = marker.Range;
            }

            probe.Advance(150, engine);
        }

        if (marksOnlyWhenTheDragEnds)
        {
            part.MarkedBars = drag.Finish();
        }

        probe.Advance(300, engine);
        var sentDuringDrag = probe.Messages.Skip(messagesBefore).ToList();
        // A restart is read from the log as the all-notes-off the engine sends on channel 0 when it is stopped (a loop round sends none).
        int resets = sentDuringDrag.Count(message => message.Channel == 0 && message.IsController(AllNotesOff));
        return (part.Restarts - startedWith, resets);
    }

    [Fact]
    public void DraggingANewMarkWhileLoopIsOn_RestartsTheSoundOnce_WhenTheDragEnds()
    {
        var (restartsAtRelease, resetsAtRelease) = DragNewMark(marksOnlyWhenTheDragEnds: true);
        var (restartsPerBar, resetsPerBar) = DragNewMark(marksOnlyWhenTheDragEnds: false);

        Assert.Equal(1, restartsAtRelease);
        Assert.Equal(1, resetsAtRelease);
        // Before the fix every bar the drag crossed was a new mark: six restarts for bars 3 to 8.
        Assert.Equal(6, restartsPerBar);
        Assert.Equal(6, resetsPerBar);
        output.WriteLine($"SOUND-FIX L03-006 Loop drag: a drag over bars 3 to 8 restarts the sound {restartsAtRelease} time (all-notes-off bursts in the log: {resetsAtRelease}); marking on every bar crossed gave {restartsPerBar} restarts ({resetsPerBar} bursts)");
    }

    // ----- Leaving an area (QA-X18-007) -----

    [Fact]
    public void X18_007_LeavingTheStartArea_StopsTheResultsSound_AndStayingDoesNot()
    {
        // MainViewModel.OnSelectedAreaChanged asks AreaSound and, when it says yes, stops the results' player (StopPlaying): the engine's Stop.
        int stopped = 0;
        int hangingAfter = 0;
        int silencedChannels = 0;
        foreach (bool isStartAreaShown in new[] { true, false })
        {
            var (probe, engine) = NewProbe();
            engine.Play(HeldOnThreeChannels(), 0);
            probe.Advance(1000, engine);
            int before = probe.Messages.Count;

            if (AreaSound.StopsResultsSound(isStartAreaShown, engine.IsPlaying))
            {
                engine.Stop();
                stopped++;
                hangingAfter = probe.HangingNotes();
                silencedChannels = probe.Messages.Skip(before).Where(message => message.IsController(AllNotesOff)).Select(message => message.Channel).Distinct().Count();
            }
            else
            {
                Assert.Equal(before, probe.Messages.Count);
                Assert.Equal(3, probe.HangingNotes());
            }
        }

        Assert.Equal(1, stopped);
        Assert.Equal(0, hangingAfter);
        Assert.Equal(ChannelCount, silencedChannels);
        Assert.False(AreaSound.StopsResultsSound(isStartAreaShown: false, resultsSoundPlays: false));
        output.WriteLine($"SOUND-FIX X18-007 Area change: moving from Start to another area ended the 3 sounding notes (0 hanging) and sent all-notes-off on {silencedChannels} of {ChannelCount} channels; staying on Start sent 0 messages and left 3 notes sounding; with nothing playing no stop is asked for");
    }

    // ----- X18 playback findings -----

    [Fact]
    public void X18_001_AStartOrLoopStartJustAfterANoteOn_StillStrikesThatNote_AtEveryRound()
    {
        // The song's third quarter note (key 42) starts at 1000 ms; the start is a fraction of a microsecond after it (a score position is not whole microseconds).
        var (plain, plainEngine) = NewProbe();
        plain.PlayToEnd(plainEngine, SoundTimeline.From(QuarterSong(2)), 1000.0003);
        var first = plain.Notes()[0];

        var (looped, loopEngine) = NewProbe();
        loopEngine.SetLoop(1000.0003, 3000.0003);
        loopEngine.Play(SoundTimeline.From(QuarterSong(3)), 1000.0003);
        looped.Advance(6500, loopEngine);
        int strikes = looped.Notes().Count(note => note.Key == 42);

        Assert.Equal(42, first.Key);
        Assert.Equal(PlaybackEngine.LeadMilliseconds, first.StartMilliseconds, 1);
        // Rounds of 2000 ms from 10 ms: strikes at 10, 2010, 4010 and 6010.
        Assert.Equal(4, strikes);
        output.WriteLine($"SOUND-FIX X18-001 First note of a start: a start 0.0003 ms after a note-on strikes it {first.StartMilliseconds:0} ms after Play; a loop starting there struck it {strikes} times in 6500 ms (4 rounds)");
    }

    [Fact]
    public void X18_002_ARangeOrLoopEndingExactlyAtANoteOn_DoesNotStrikeThatNote()
    {
        // Notes of 500 ms: the third (key 42) starts at 1000 ms, exactly where the played range and the loop end.
        var (range, rangeEngine) = NewProbe();
        rangeEngine.Play(SoundTimeline.From(QuarterSong(2)), 0, until: 1000);
        range.Advance(1000 + PlaybackEngine.TailMilliseconds, rangeEngine);

        var (looped, loopEngine) = NewProbe();
        loopEngine.SetLoop(0, 1000);
        loopEngine.Play(SoundTimeline.From(QuarterSong(2)), 0);
        looped.Advance(3500, loopEngine);

        Assert.Equal([40, 41], range.Notes().Select(note => note.Key));
        Assert.Equal(0, range.HangingNotes());
        Assert.DoesNotContain(range.Notes(), note => note.LengthMilliseconds < 5);
        Assert.DoesNotContain(looped.Notes(), note => note.Key == 42);
        int rounds = looped.Notes().Count(note => note.Key == 40);
        Assert.True(rounds >= 3);
        output.WriteLine($"SOUND-FIX X18-002 End of a range or loop: a range ending at the note's start struck {range.Notes().Count(note => note.Key == 42)} of the note after it and left {range.HangingNotes()} hanging; a loop of 2 notes went round {rounds} times in 3500 ms and struck the note after it {looped.Notes().Count(note => note.Key == 42)} times");
    }

    [Fact]
    public void X18_003_ACountInFromTheMiddleOfABar_ClicksOnTheSongsOwnBeats()
    {
        var bars = Enumerable.Range(0, 4).Select(bar => new PlayedBar(bar * BarMilliseconds, (bar + 1) * BarMilliseconds, 4, 4)).ToList();
        var (probe, engine) = NewProbe();
        var countIn = ClickTrack.CountInBefore(bars, 2750);
        engine.Play(SoundTimeline.From(QuarterSong(4)), 2750, countIn: countIn);
        probe.Advance(PlaybackEngine.LeadMilliseconds + 2000 + 300, engine);

        var played = probe.Notes();
        var clicks = played.Where(note => note.Channel == ClickTrack.DrumChannel).ToList();
        // The song's first note after the start (3000 ms) fixes the clock: song time = probe time - its probe time + 3000.
        double songNoteAt = played.First(note => note.Channel != ClickTrack.DrumChannel).StartMilliseconds;
        var clickSongTimes = clicks.Select(click => click.StartMilliseconds - songNoteAt + 3000).ToList();
        double worstOffGrid = clickSongTimes.Max(time => Math.Abs(time - (Math.Round(time / QuarterMilliseconds) * QuarterMilliseconds)));

        Assert.Equal(4, clicks.Count);
        Assert.InRange(worstOffGrid, 0, 1);
        Assert.Equal([ClickTrack.BeatKey, ClickTrack.BeatKey, ClickTrack.FirstBeatKey, ClickTrack.BeatKey], clicks.Select(click => click.Key));
        output.WriteLine($"SOUND-FIX X18-003 Count-in from 2750 ms: {clicks.Count} clicks at song times {string.Join(", ", clickSongTimes.Select(time => time.ToString("0", System.Globalization.CultureInfo.InvariantCulture)))} ms; the largest distance from the beat grid is {worstOffGrid:0.##} ms; the high click is on the bar line (2000 ms)");
    }

    [Fact]
    public void X18_009_AnOutputOpenedAgain_GetsTheSettingsAgain_WithoutCuttingANote_AndALostOneEndsThePlay()
    {
        var (probe, engine) = NewProbe();
        probe.Opened = 1;
        engine.Play(SoundTimeline.From(QuarterSong(4)), 0);
        probe.Advance(1700, engine);
        int before = probe.Messages.Count;
        double reopenedAt = probe.Milliseconds;

        probe.Opened = 2;
        probe.Advance(5, engine);
        var resent = probe.Messages.Skip(before).Where(message => message.Milliseconds <= reopenedAt + 1).ToList();
        int settings = resent.Count(message => message.Kind is 0xB0 or 0xC0);
        int cut = resent.Count(message => message.IsNoteOff);

        int lost = 0;
        double lostAt = 0;
        engine.OutputLost += () => (lost, lostAt) = (lost + 1, probe.Milliseconds);
        (probe.IsOpen, probe.IsAvailable) = (false, false);
        double closedAt = probe.Milliseconds;
        probe.Advance(PlaybackEngine.OutputLostMilliseconds + 500, engine);

        Assert.Contains(resent, message => message.Kind == 0xC0);
        Assert.Equal(0, cut);
        Assert.Equal(1, lost);
        Assert.False(engine.IsPlaying);
        output.WriteLine($"SOUND-FIX X18-009 Output opened again: {settings} setting messages (instrument, volume, pan) re-sent within 1 ms, {cut} notes cut; an output that stayed closed ended the play after {lostAt - closedAt:0} ms (limit {PlaybackEngine.OutputLostMilliseconds:0})");
    }

    [Fact]
    public void X18_010_TheResultsCountInKeepsItsLoudness_WhenTheDrumChannelIsTurnedDown()
    {
        const int DrumVolume = 120;
        var file = Dry.MidiFile.Read(new MemoryStream(QuarterSong(3)));
        file.Chunks.OfType<Dry.TrackChunk>().First().Events.Insert(0, new Dry.ControlChangeEvent((SevenBitNumber)7, (SevenBitNumber)DrumVolume) { Channel = (FourBitNumber)9 });
        using var stream = new MemoryStream();
        file.Write(stream);
        var request = new PracticeRequest(CountIn: true);
        Assert.True(PracticePlayback.TryMake(stream.ToArray(), request, out var result, out string problem), problem);
        var countIn = PracticePlayback.CountInAt(result!, request, TimeSpan.Zero)!;

        var (probe, engine) = NewProbe();
        engine.Play(SoundTimeline.From(result!.Midi), 0, countIn: countIn);
        probe.Advance(PlaybackEngine.LeadMilliseconds + countIn.LengthMilliseconds, engine);

        var clicks = probe.Notes().Where(note => note.Channel == ClickTrack.DrumChannel).ToList();
        // What the synth hears: the velocity at the drum channel volume that is in force when the click comes.
        int VolumeAt(ProbeNote click) => probe.Messages.Last(message => message is { Kind: 0xB0, Channel: ClickTrack.DrumChannel, Data1: 7 } && message.Milliseconds <= click.StartMilliseconds).Data2;
        double Loudness(ProbeNote click) => click.Velocity * VolumeAt(click) / 127.0;
        Assert.Equal(4, clicks.Count);
        Assert.InRange(Loudness(clicks[0]), ClickTrack.FirstBeatVelocity - 1, ClickTrack.FirstBeatVelocity + 1);
        Assert.All(clicks.Skip(1), click => Assert.InRange(Loudness(click), ClickTrack.BeatVelocity - 1, ClickTrack.BeatVelocity + 1));
        output.WriteLine($"SOUND-FIX X18-010 Results count-in on a drum channel at volume {DrumVolume}/127: click velocities {string.Join(", ", clicks.Select(click => click.Velocity))} sound as {string.Join(", ", clicks.Select(click => Loudness(click).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)))} (wanted {ClickTrack.FirstBeatVelocity}, then {ClickTrack.BeatVelocity})");
    }

    [Fact]
    public void R2_B10_007_TheFirstNoteOfALaterLoopComesOneBeatAfterTheLastClick()
    {
        var request = new PracticeRequest(CountIn: true, FirstBar: 2, LastBar: 3);
        Assert.True(PracticePlayback.TryMake(QuarterSong(3), request, out var result, out string problem), problem);
        double loopStart = result!.Loop!.Start.TotalMilliseconds;
        var countIn = PracticePlayback.CountInAt(result, request, result.Loop.Start)!;

        var (probe, engine) = NewProbe();
        engine.Play(SoundTimeline.From(result.Midi), loopStart, countIn: countIn);
        probe.Advance(PlaybackEngine.LeadMilliseconds + (countIn.LengthMilliseconds / 2), engine);

        // The line stands at the loop's start while the clicks sound.
        Assert.Equal(loopStart, engine.Position, 1.0);

        probe.Advance((countIn.LengthMilliseconds / 2) + QuarterMilliseconds, engine);
        var played = probe.Notes();
        var lastClick = played.Last(note => note.Channel == ClickTrack.DrumChannel);
        var firstNote = played.First(note => note.Channel != ClickTrack.DrumChannel);
        Assert.Equal(4, played.Count(note => note.Channel == ClickTrack.DrumChannel));
        Assert.InRange(firstNote.StartMilliseconds - lastClick.StartMilliseconds, QuarterMilliseconds - 1, QuarterMilliseconds + 1);
    }
}
