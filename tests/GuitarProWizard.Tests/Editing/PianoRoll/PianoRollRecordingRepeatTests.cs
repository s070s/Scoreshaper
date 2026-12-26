using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// A take that runs past a repeat (FR-N06, BR-GH22, BR-GH24): the song plays its bars in another order than written, so every note lands in the written bar that
/// was sounding, and a bar played twice keeps what the later pass played. At 120 bpm a bar is 2000 ms and a quarter note 500 ms. The bars play in the order
/// 1, 2, 3, 2, 3, 4 (written bars 0 to 3 as 0, 1, 2, 1, 2, 3): bar 1 sounds from 2000 ms, bar 2 from 4000, bar 1 again from 6000, bar 2 again from 8000.
/// </summary>
public class PianoRollRecordingRepeatTests
{
    private const int Quarter = 960;
    private const int BarTicks = 3840;
    private const int Step = 240;
    private const int PassOnePitch = 52;
    private const int PassTwoPitch = 54;
    private const int OtherBarPitch = 53;
    private const double ClockBeforeSongTime = 1000;
    private const double BarMilliseconds = 2000;
    private const double QuarterMilliseconds = 500;
    private const string EmptyBars = "\\tempo 120 . :4 r r r r | \\ro r r r r | \\rc 2 r r r r | r r r r |";
    private const string BarsWithNotes = "\\tempo 120 . :4 1.6 r r r | \\ro 2.6 r r r | \\rc 2 3.6 r r r | 4.6 r r r |";

    private static readonly RollRecordingTarget Target = new(0, 0, 0, Step, false);

    private static (RollPlayOrder Order, EditorPlayback Playback) PlayOrderOf(string alphaTex, out EditorScreen screen) =>
        PlayOrderOf(TestSongs.FromAlphaTex(alphaTex), out screen);

    private static (RollPlayOrder Order, EditorPlayback Playback) PlayOrderOf(Score score, out EditorScreen screen)
    {
        screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        var playback = new EditorPlayback(screen.Score);
        Assert.True(playback.TryPrepare(out _, out string problem), problem);
        return (new RollPlayOrder(playback.WrittenTickAt, playback.PlayedBars(), RollTimeMap.From(screen.Score).SongEnd), playback);
    }

    /// <summary>A take that starts at the written bar <paramref name="startBar"/>, heard at the song time <paramref name="startMilliseconds"/>; the clock reads that time minus 1000.</summary>
    private static RollRecordingSession Started(RollPlayOrder? order, int startBar, double startMilliseconds, Func<double?>? sleptAt = null)
    {
        var session = new RollRecordingSession();
        session.Start(
            RollTempoMap.Steady(120), startBar * BarTicks, startMilliseconds, startMilliseconds, startMilliseconds - ClockBeforeSongTime, 100, Target, 0, RollTidying.Off, order, sleptAt);
        return session;
    }

    private const double EightHours = 8 * 60 * 60 * 1000;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ATakeEndedAfterASleepOfThePc_LeavesEveryNoteAfterThePlaceReached(bool hasRepeats)
    {
        var (order, _) = PlayOrderOf(BarsWithNotes, out _);
        double placeReached = BarMilliseconds + (2 * QuarterMilliseconds);
        var session = Started(hasRepeats ? order : null, startBar: 0, startMilliseconds: 0, () => placeReached);
        Play(session, PassOnePitch, QuarterMilliseconds);
        // Held over the sleep: it ends at the place reached. The key after it is not taken.
        session.Feed(MidiInputEvent.NoteOn(OtherBarPitch, 90, Clock(BarMilliseconds)));
        Play(session, PassTwoPitch, 3 * BarMilliseconds);

        var result = session.Stop(Clock(EightHours));

        Assert.StartsWith("The PC was asleep, so recording stopped.", result.Message, StringComparison.Ordinal);
        Assert.Equal(2, result.NoteCount);
        Assert.Equal(
            [(Quarter, PassOnePitch), (BarTicks, OtherBarPitch), (2L * BarTicks, 43), (3L * BarTicks, 44)],
            WrittenBy(result, BarsWithNotes));
        Assert.Equal(Quarter * 2, result.Command!.Take.Notes[1].ExactLengthTicks);
    }

    [Fact]
    public void ASleepInTheCountIn_GivesAnEmptyTake()
    {
        var session = Started(null, startBar: 0, startMilliseconds: 0, () => -QuarterMilliseconds);
        Play(session, PassOnePitch, 3 * BarMilliseconds);

        var result = session.Stop(Clock(EightHours));

        Assert.Null(result.Command);
        Assert.StartsWith("The PC was asleep, so recording stopped. Nothing was played", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AKeyboardLostFirstAfterASleep_EndsTheTakeAtThePlaceTheEngineReached()
    {
        var clock = new HandClock();
        var engine = new PlaybackEngine(new NoSound(), clock);
        engine.Play(SoundTimeline.From(OneLongNote()), 0, endOfMusic: 20_000);
        clock.Milliseconds = PlaybackEngine.LeadMilliseconds + (2 * QuarterMilliseconds);
        engine.Pump();
        var session = Started(null, startBar: 0, startMilliseconds: 0, () => engine.PlaceBeforeSleep);
        Play(session, PassOnePitch, 0);
        clock.Milliseconds += EightHours;

        var result = session.Stop(Clock(clock.Milliseconds), "MIDI keyboard Keys was unplugged.");

        Assert.Equal("The PC was asleep, so recording stopped. MIDI keyboard Keys was unplugged.", result.Message);
        Assert.Equal([(0L, PassOnePitch), (BarTicks, 42), (2L * BarTicks, 43), (3L * BarTicks, 44)], WrittenBy(result, BarsWithNotes));
    }

    private sealed class HandClock : IPlaybackClock
    {
        public double Milliseconds { get; set; }
    }

    private sealed class NoSound : ISoundOutput
    {
        public void Send(int message)
        {
        }
    }

    private static byte[] OneLongNote()
    {
        var chunk = new Melanchall.DryWetMidi.Core.TrackChunk(
            new Melanchall.DryWetMidi.Core.NoteOnEvent((Melanchall.DryWetMidi.Common.SevenBitNumber)60, (Melanchall.DryWetMidi.Common.SevenBitNumber)100),
            new Melanchall.DryWetMidi.Core.NoteOffEvent((Melanchall.DryWetMidi.Common.SevenBitNumber)60, (Melanchall.DryWetMidi.Common.SevenBitNumber)0) { DeltaTime = 960 });
        using var stream = new MemoryStream();
        new Melanchall.DryWetMidi.Core.MidiFile(chunk).Write(stream);
        return stream.ToArray();
    }

    private static double Clock(double songMilliseconds) => songMilliseconds - ClockBeforeSongTime;

    private static void Play(RollRecordingSession session, int key, double songMilliseconds)
    {
        session.Feed(MidiInputEvent.NoteOn(key, 90, Clock(songMilliseconds)));
        session.Feed(MidiInputEvent.NoteOff(key, Clock(songMilliseconds + QuarterMilliseconds)));
    }

    private static List<(long Start, int Pitch)> WrittenBy(RollRecordingResult result, string alphaTex)
    {
        Assert.NotNull(result.Command);
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
        Assert.True(screen.Apply(result.Command!).Success);
        return RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 0, 0)).Select(note => (note.Start, note.Pitch)).OrderBy(note => note.Start).ToList();
    }

    [Fact]
    public void NotesAfterTheJumpBack_LandInTheWrittenBarThatWasSounding()
    {
        var (order, _) = PlayOrderOf(EmptyBars, out _);
        var session = Started(order, startBar: 1, startMilliseconds: BarMilliseconds);
        Play(session, PassOnePitch, 2 * BarMilliseconds + QuarterMilliseconds);
        Play(session, PassTwoPitch, 3 * BarMilliseconds + QuarterMilliseconds);

        var result = session.Stop(Clock((3 * BarMilliseconds) + (2 * QuarterMilliseconds)));

        // Written bar 3 (index 2) is played second, then the jump back plays written bar 2 (index 1) again: its second beat, not tick 3840 plus 6500 ms.
        Assert.Equal([(BarTicks + Quarter, PassTwoPitch), ((2L * BarTicks) + Quarter, PassOnePitch)], WrittenBy(result, EmptyBars));
    }

    [Fact]
    public void ABarPlayedTwice_KeepsOnlyTheLaterPass_AndABarPlayedOnce_KeepsItsNotes()
    {
        var (order, _) = PlayOrderOf(EmptyBars, out _);
        var session = Started(order, startBar: 1, startMilliseconds: BarMilliseconds);
        Play(session, PassOnePitch, BarMilliseconds + QuarterMilliseconds);
        Play(session, OtherBarPitch, 2 * BarMilliseconds + QuarterMilliseconds);
        Play(session, PassTwoPitch, 3 * BarMilliseconds + QuarterMilliseconds);

        var result = session.Stop(Clock((3 * BarMilliseconds) + (2 * QuarterMilliseconds)));

        Assert.Equal(2, result.NoteCount);
        Assert.Equal([(BarTicks + Quarter, PassTwoPitch), ((2L * BarTicks) + Quarter, OtherBarPitch)], WrittenBy(result, EmptyBars));
    }

    [Fact]
    public void ABarPlayedTwice_WithNothingPlayedTheSecondTime_KeepsTheFirstPass()
    {
        var (order, _) = PlayOrderOf(EmptyBars, out _);
        var session = Started(order, startBar: 1, startMilliseconds: BarMilliseconds);
        Play(session, PassOnePitch, BarMilliseconds + QuarterMilliseconds);

        // The take runs on into the second pass of the bar, where nothing is played: the later pass has no note there, but it did not replace what was played.
        var result = session.Stop(Clock(3 * BarMilliseconds + 100));

        Assert.Equal([(BarTicks + Quarter, PassOnePitch)], WrittenBy(result, EmptyBars));
    }

    [Fact]
    public void TheTake_ReplacesTheNotesOfTheStretchesItPlayed_AndNoOthers()
    {
        var (order, _) = PlayOrderOf(BarsWithNotes, out _);

        // The take starts in written bar 3 (index 2, at 4000 ms), jumps back and ends in the second beat of bar 2 (index 1): its ends are 11520 and 4800.
        var session = Started(order, startBar: 2, startMilliseconds: 2 * BarMilliseconds);
        Play(session, PassOnePitch, (2 * BarMilliseconds) + QuarterMilliseconds);
        Play(session, PassTwoPitch, (3 * BarMilliseconds) + QuarterMilliseconds);
        var result = session.Stop(Clock((3 * BarMilliseconds) + (3 * QuarterMilliseconds)));

        var written = WrittenBy(result, BarsWithNotes);

        // Old notes: bar 1 (tick 0) and bar 4 (tick 11520) stay; bar 2 (3840) and bar 3 (7680) were played by the take, so they are replaced.
        Assert.Equal(
            [(0L, 41), (BarTicks + Quarter, PassTwoPitch), ((2L * BarTicks) + Quarter, PassOnePitch), (3L * BarTicks, 44)],
            written);
    }

    [Fact]
    public void AKeyHeldAcrossTheJumpBack_EndsAtTheRepeatSign()
    {
        var (order, _) = PlayOrderOf(EmptyBars, out _);
        var session = Started(order, startBar: 2, startMilliseconds: 2 * BarMilliseconds);
        session.Feed(MidiInputEvent.NoteOn(PassOnePitch, 90, Clock((3 * BarMilliseconds) - QuarterMilliseconds)));
        session.Feed(MidiInputEvent.NoteOff(PassOnePitch, Clock((3 * BarMilliseconds) + QuarterMilliseconds)));
        Play(session, PassTwoPitch, (3 * BarMilliseconds) + (2 * QuarterMilliseconds));

        var result = session.Stop(Clock((3 * BarMilliseconds) + (3 * QuarterMilliseconds)));

        Assert.Equal(2, result.NoteCount);
        var held = result.Command!.Take.Notes.Single(note => note.Pitch == PassOnePitch);
        Assert.Equal(((3L * BarTicks) - Quarter, Quarter), (held.ExactStartTick, held.ExactLengthTicks));
    }

    // Bars 1 to 3 repeat, bar 3 is the first ending and bar 4 the second: played 1, 2, 3, 1, 2, 4.
    private const string TwoEndings = "\\tempo 120 . \\ro :4 r r r r | r r r r | \\ae 1 \\rc 2 r r r r | \\ae 2 r r r r |";

    // Beat 4 of bar 2 in the second pass, and 400 ms into bar 4.
    private const double BeforeTheJump = (4 * BarMilliseconds) + (3 * QuarterMilliseconds);
    private const double AfterTheJump = (5 * BarMilliseconds) + 400;

    [Fact]
    public void AKeyHeldOverASkippedEnding_EndsWhereItsBarsEnd()
    {
        var (order, _) = PlayOrderOf(TwoEndings, out _);
        var session = Started(order, startBar: 0, startMilliseconds: 0);
        session.Feed(MidiInputEvent.NoteOn(PassOnePitch, 90, Clock(BeforeTheJump)));
        session.Feed(MidiInputEvent.NoteOff(PassOnePitch, Clock(AfterTheJump)));

        var result = session.Stop(Clock(AfterTheJump + QuarterMilliseconds));

        var held = Assert.Single(result.Command!.Take.Notes);
        Assert.Equal((6720L, 960), (held.ExactStartTick, held.ExactLengthTicks));
    }

    [Fact]
    public void APedalHeldOverASkippedEnding_IsOnePressBeforeItAndOneAfterIt()
    {
        var (order, _) = PlayOrderOf(TwoEndings, out _);
        var session = Started(order, startBar: 0, startMilliseconds: 0);
        // Bar 3, the first ending, is played once with a press of its own.
        session.Feed(MidiInputEvent.SustainOn(Clock((2 * BarMilliseconds) + QuarterMilliseconds)));
        session.Feed(MidiInputEvent.SustainOff(Clock((2 * BarMilliseconds) + (2 * QuarterMilliseconds))));
        Play(session, PassOnePitch, BarMilliseconds);
        session.Feed(MidiInputEvent.SustainOn(Clock(BeforeTheJump)));
        session.Feed(MidiInputEvent.SustainOff(Clock(AfterTheJump)));

        var result = session.Stop(Clock(AfterTheJump + QuarterMilliseconds));

        Assert.Equal(
            [new RecordedPedal(8640, 960), new RecordedPedal(6720, 960), new RecordedPedal(11520, 768)],
            result.Command!.Take.Pedals);
    }

    [Fact]
    public void RunsBetween_JoinsBarsThatFollowEachOtherAndStartsANewRunAtTheJump()
    {
        var (order, _) = PlayOrderOf(EmptyBars, out _);

        var runs = order.RunsBetween(BarMilliseconds, (3 * BarMilliseconds) + QuarterMilliseconds);

        Assert.Equal(2, runs.Count);
        Assert.Equal((1L * BarTicks, 3L * BarTicks), (runs[0].FromTick, runs[0].UntilTick));
        Assert.Equal((1L * BarTicks, (1L * BarTicks) + Quarter), (runs[1].FromTick, runs[1].UntilTick));
        Assert.Equal([new RollTickSpan(BarTicks, 3L * BarTicks)], RollPlayOrder.SpansOf(runs));
    }

    [Fact]
    public void ASongWithoutARepeat_RecordsTheSameWithOrWithoutThePlayOrder()
    {
        const string noRepeat = "\\tempo 120 . :4 r r r r | r r r r |";
        var (order, _) = PlayOrderOf(noRepeat, out _);
        var withOrder = Started(order, startBar: 0, startMilliseconds: 0);
        Play(withOrder, PassOnePitch, QuarterMilliseconds + BarMilliseconds);
        var result = withOrder.Stop(Clock(BarMilliseconds + (2 * QuarterMilliseconds)));

        Assert.Equal([(BarTicks + Quarter, PassOnePitch)], WrittenBy(result, noRepeat));
    }

    [Fact]
    public void ANotePlayedOneBarAfterTheEndOfTheSong_IsWrittenThere_InAnAddedBar_AndOneUndoTakesBoth()
    {
        const string twoBars = "\\tempo 120 . :4 r r r r | r r r r |";
        var (order, _) = PlayOrderOf(twoBars, out var screen);
        var session = Started(order, startBar: 0, startMilliseconds: 0);
        Play(session, PassOnePitch, (2 * BarMilliseconds) + QuarterMilliseconds);
        var result = session.Stop(Clock((2 * BarMilliseconds) + (3 * QuarterMilliseconds)));
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(screen.Apply(result.Command!).Success);

        Assert.Equal(3, screen.Score.MasterBars.Count);
        var note = Assert.Single(RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 0, 0)));
        Assert.Equal((2L * BarTicks) + Quarter, note.Start);
        Assert.InRange(note.SoundTicks, Quarter - 4, Quarter + 4);
        screen.Undo();
        Assert.Equal(2, screen.Score.MasterBars.Count);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    /// <summary>A key on the second beat of the played bar (0 is the first bar heard), held for one beat.</summary>
    private static void PlayIn(RollRecordingSession session, IReadOnlyList<PlayedBar> bars, int played, int key)
    {
        double beat = bars[played].BeatLengthMilliseconds;
        session.Feed(MidiInputEvent.NoteOn(key, 90, Clock(bars[played].StartMilliseconds + beat)));
        session.Feed(MidiInputEvent.NoteOff(key, Clock(bars[played].StartMilliseconds + (2 * beat))));
    }

    /// <summary>Writes the take of the session into the screen's song, gives its notes by written place, and checks that one Undo gives the old song back.</summary>
    private static List<(long Start, int Pitch)> Written(EditorScreen screen, RollRecordingSession session, double stopMilliseconds)
    {
        var result = session.Stop(Clock(stopMilliseconds));
        Assert.NotNull(result.Command);
        var before = EditTestHelper.SavedContent(screen.Score);
        var applied = screen.Apply(result.Command!);
        Assert.True(applied.Success, applied.Message);
        var notes = RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 0, 0))
            .Select(note => (Step * (long)Math.Round(note.Start / (double)Step), note.Pitch)).OrderBy(note => note.Item1).ThenBy(note => note.Pitch).ToList();
        screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        return notes;
    }

    private static List<(long From, long Until)> Stretches(IEnumerable<RollPlayedRun> runs) => [.. runs.Select(run => (run.FromTick, run.UntilTick))];

    private static string TwoBarsRepeated(int tempo) => $"\\tempo {tempo} . \\ro :4 r r r r | \\rc 2 r r r r |";

    /// <summary>Bars with one old note each on the first beat: fret 1 in bar 1, fret 2 in bar 2 and so on (pitch 40 plus the fret).</summary>
    private static Score NumberedBars(int tempo, int count, params (int Bar, Direction Direction)[] directions)
    {
        var bars = string.Join(" | ", Enumerable.Range(1, count).Select(fret => $":4 {fret}.6 r r r"));
        var score = TestSongs.FromAlphaTex($"\\tempo {tempo} . {bars} |");
        directions.ToList().ForEach(entry => score.MasterBars[entry.Bar].AddDirection(entry.Direction));
        return score;
    }

    [Theory]
    [InlineData(40)]
    [InlineData(60)]
    [InlineData(62)]
    [InlineData(63)]
    [InlineData(120)]
    [InlineData(300)]
    public void RunsBetween_GivesTheSameRunsAtEveryTempo(int tempo)
    {
        var (order, playback) = PlayOrderOf(TwoBarsRepeated(tempo), out _);

        var runs = order.RunsBetween(0, playback.PlayedBars()[^1].EndMilliseconds);

        Assert.Equal([(0L, 2L * BarTicks), (0L, 2L * BarTicks)], Stretches(runs));
    }

    [Theory]
    [InlineData(40)]
    [InlineData(60)]
    [InlineData(62)]
    [InlineData(63)]
    [InlineData(120)]
    [InlineData(300)]
    public void AtEveryTempo_ABarPlayedTwice_KeepsOnlyTheLaterRound(int tempo)
    {
        var (order, playback) = PlayOrderOf($"\\tempo {tempo} . :4 r r r r | \\ro r r r r | \\rc 2 r r r r | r r r r |", out var screen);
        var bars = playback.PlayedBars();
        var session = Started(order, startBar: 1, bars[1].StartMilliseconds);
        PlayIn(session, bars, 1, PassOnePitch);
        PlayIn(session, bars, 2, OtherBarPitch);
        PlayIn(session, bars, 3, PassTwoPitch);

        var written = Written(screen, session, bars[3].StartMilliseconds + (3 * bars[3].BeatLengthMilliseconds));

        Assert.Equal([(BarTicks + Quarter, PassTwoPitch), ((2L * BarTicks) + Quarter, OtherBarPitch)], written);
    }

    [Theory]
    [InlineData(40)]
    [InlineData(60)]
    [InlineData(62)]
    [InlineData(63)]
    [InlineData(120)]
    [InlineData(300)]
    public void TheSameKeyInBothRounds_IsWrittenOnce_AndTheTakeIsNotRefused(int tempo)
    {
        var (order, playback) = PlayOrderOf($"\\tempo {tempo} . \\track \"P\" \\instrument piano \\tuning piano \\ro :4 r r r r | \\rc 2 r r r r |", out var screen);
        var bars = playback.PlayedBars();
        var session = Started(order, startBar: 0, startMilliseconds: 0);
        Enumerable.Range(0, 4).ToList().ForEach(played => PlayIn(session, bars, played, PassOnePitch));

        var written = Written(screen, session, bars[3].StartMilliseconds + (3 * bars[3].BeatLengthMilliseconds));

        Assert.Equal([(Quarter, PassOnePitch), (BarTicks + Quarter, PassOnePitch)], written);
    }

    [Theory]
    [InlineData(40)]
    [InlineData(60)]
    [InlineData(62)]
    [InlineData(63)]
    [InlineData(120)]
    [InlineData(300)]
    public void WithDaCapoAlCoda_ATakeFromBarFour_LeavesTheOldNoteOfBarThree(int tempo)
    {
        var score = NumberedBars(tempo, 6, (1, Direction.JumpDaCoda), (3, Direction.JumpDaCapoAlCoda), (4, Direction.TargetCoda));
        var (order, playback) = PlayOrderOf(score, out var screen);
        var bars = playback.PlayedBars();
        Assert.Equal(8, bars.Count);
        var session = Started(order, startBar: 3, bars[3].StartMilliseconds);
        Enumerable.Range(3, 4).ToList().ForEach(played => PlayIn(session, bars, played, PassOnePitch));

        var written = Written(screen, session, bars[6].StartMilliseconds + (3 * bars[6].BeatLengthMilliseconds));

        // Heard from bar 4: bars 4, 1, 2 and 5. Their old notes are replaced, those of bars 3 and 6 stay.
        Assert.Equal(
            [(Quarter, PassOnePitch), (BarTicks + Quarter, PassOnePitch), (2L * BarTicks, 43), ((3L * BarTicks) + Quarter, PassOnePitch),
                ((4L * BarTicks) + Quarter, PassOnePitch), (5L * BarTicks, 46)],
            written);
    }

    [Theory]
    [InlineData(40)]
    [InlineData(60)]
    [InlineData(62)]
    [InlineData(63)]
    [InlineData(120)]
    [InlineData(300)]
    public void WithTwoEndings_ATakeThatBeginsInRoundTwo_LeavesTheFirstEndingAlone(int tempo)
    {
        var score = TestSongs.FromAlphaTex($"\\tempo {tempo} . \\ro :4 1.6 r r r | \\ae 1 \\rc 2 2.6 r r r | \\ae 2 3.6 r r r | 4.6 r r r |");
        var (order, playback) = PlayOrderOf(score, out var screen);
        var bars = playback.PlayedBars();
        Assert.Equal(5, bars.Count);
        var session = Started(order, startBar: 0, bars[2].StartMilliseconds);
        PlayIn(session, bars, 2, PassOnePitch);
        PlayIn(session, bars, 3, PassTwoPitch);

        var written = Written(screen, session, bars[3].StartMilliseconds + (3 * bars[3].BeatLengthMilliseconds));

        Assert.Equal([(Quarter, PassOnePitch), (BarTicks, 42), ((2L * BarTicks) + Quarter, PassTwoPitch), (3L * BarTicks, 44)], written);
    }

    [Theory]
    [InlineData(40)]
    [InlineData(60)]
    [InlineData(62)]
    [InlineData(63)]
    [InlineData(120)]
    [InlineData(300)]
    public void ASongThatGetsSlowOnlyInTheLastBarOfTheRepeat_HasTwoRuns(int tempo)
    {
        var (order, playback) = PlayOrderOf($"\\tempo 120 . \\ro \\tempo 120 :4 r r r r | \\rc 2 \\tempo {tempo} r r r r |", out _);

        var runs = order.RunsBetween(0, playback.PlayedBars()[^1].EndMilliseconds);

        Assert.Equal([(0L, 2L * BarTicks), (0L, 2L * BarTicks)], Stretches(runs));
    }

    [Fact]
    public void AFermataBeforeTheRepeatSign_StillStartsANewRunAtTheJump()
    {
        var score = TestSongs.FromAlphaTex(TwoBarsRepeated(120));
        score.MasterBars[1].AddFermata(3 * Quarter, new Fermata { Type = FermataType.Medium, Length = 1 });
        var (order, playback) = PlayOrderOf(score, out _);

        var runs = order.RunsBetween(0, playback.PlayedBars()[^1].EndMilliseconds);

        Assert.Equal([(0L, 2L * BarTicks), (0L, 2L * BarTicks)], Stretches(runs));
    }

    [Theory]
    [InlineData(40)]
    [InlineData(60)]
    [InlineData(62)]
    [InlineData(63)]
    [InlineData(120)]
    [InlineData(300)]
    public void ATakeStoppedJustBeforeAJump_KeepsItsLastBar(int tempo)
    {
        var (order, playback) = PlayOrderOf(TwoBarsRepeated(tempo), out _);
        var bars = playback.PlayedBars();
        var (oneBar, oneBarPlayback) = PlayOrderOf($"\\tempo {tempo} . \\ro \\rc 2 :4 r r r r |", out _);

        var runs = order.RunsBetween(0, bars[1].EndMilliseconds - 0.1);
        var oneBarRuns = oneBar.RunsBetween(0, oneBarPlayback.PlayedBars()[0].EndMilliseconds - 0.1);
        var startedLate = order.RunsBetween(bars[1].EndMilliseconds - 0.1, bars[2].StartMilliseconds + bars[2].BeatLengthMilliseconds);

        Assert.Equal([(0L, 2L * BarTicks)], Stretches(runs));
        Assert.Equal([(0L, (long)BarTicks)], Stretches(oneBarRuns));
        Assert.Equal([new RollTickSpan(0, Quarter)], RollPlayOrder.SpansOf(startedLate));
    }

    [Theory]
    [InlineData(60)]
    [InlineData(120)]
    public void ATakeOneBarPastTheEnd_IsOneRun_AndTheNoteStandsInTheAddedBar(int tempo)
    {
        var (order, playback) = PlayOrderOf($"\\tempo {tempo} . :4 r r r r | r r r r |", out var screen);
        var bars = playback.PlayedBars();
        double barLength = bars[1].EndMilliseconds - bars[1].StartMilliseconds;
        double stop = bars[1].EndMilliseconds + barLength;
        var session = Started(order, startBar: 1, bars[1].StartMilliseconds);
        double added = bars[1].EndMilliseconds + bars[1].BeatLengthMilliseconds;
        session.Feed(MidiInputEvent.NoteOn(PassOnePitch, 90, Clock(added)));
        session.Feed(MidiInputEvent.NoteOff(PassOnePitch, Clock(added + bars[1].BeatLengthMilliseconds)));

        var run = Assert.Single(order.RunsBetween(bars[1].StartMilliseconds, stop));
        var result = session.Stop(Clock(stop));
        Assert.True(screen.Apply(result.Command!).Success);

        Assert.Equal((BarTicks, 3L * BarTicks), (run.FromTick, run.UntilTick));
        var note = Assert.Single(RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 0, 0)));
        Assert.Equal((2L * BarTicks) + Quarter, note.Start);
        Assert.InRange(note.SoundTicks, Quarter - 4, Quarter + 4);
    }

    [Theory]
    [InlineData(60)]
    [InlineData(120)]
    public void PastTheEndOfASongWithDaCapoAlFine_TheTakeGoesOnBehindTheLastWrittenBar(int tempo)
    {
        var score = NumberedBars(tempo, 8, (1, Direction.TargetFine), (3, Direction.JumpDaCapoAlFine));
        var (order, playback) = PlayOrderOf(score, out var screen);
        var bars = playback.PlayedBars();
        Assert.Equal(6, bars.Count);
        double stop = bars[5].EndMilliseconds + (bars[5].EndMilliseconds - bars[5].StartMilliseconds);
        var session = Started(order, startBar: 1, bars[5].StartMilliseconds);

        var runs = order.RunsBetween(bars[5].StartMilliseconds, stop);
        PlayIn(session, bars, 5, PassOnePitch);
        var written = Written(screen, session, stop);

        Assert.Equal([((long)BarTicks, 2L * BarTicks), (8L * BarTicks, 9L * BarTicks)], Stretches(runs));
        Assert.Equal(
            [(0L, 41), (BarTicks + Quarter, PassOnePitch), (2L * BarTicks, 43), (3L * BarTicks, 44), (4L * BarTicks, 45), (5L * BarTicks, 46),
                (6L * BarTicks, 47), (7L * BarTicks, 48)],
            written);
    }

    [Fact]
    public void RunsBetween_CountsOnAfterTheLastBar()
    {
        var (order, _) = PlayOrderOf("\\tempo 120 . :4 r r r r | r r r r |", out _);

        var run = Assert.Single(order.RunsBetween(0, (2 * BarMilliseconds) + QuarterMilliseconds));

        Assert.Equal(0, run.FromTick);
        Assert.InRange(run.UntilTick, (2 * BarTicks) + Quarter - 2, (2 * BarTicks) + Quarter + 2);
    }

    // ----- A later round counts bar by bar, and only where something was played -----

    private static RollTempoMap BarsOf(Score score) => RollTempoMap.From(score, RollTimeMap.From(score));

    /// <summary>A take from a written bar with the song's own bars, so the recorder knows where each one ends.</summary>
    private static RollRecordingSession StartedWithBars(EditorScreen screen, RollPlayOrder order, int startBar, double startMilliseconds)
    {
        var session = new RollRecordingSession();
        session.Start(
            BarsOf(screen.Score), startBar * BarTicks, startMilliseconds, startMilliseconds, startMilliseconds - ClockBeforeSongTime, 100, Target, 0, RollTidying.Off, order);
        return session;
    }

    [Theory]
    [InlineData(8000)]
    [InlineData(10000)]
    public void ABarPlayedTwice_SilentTheSecondTime_KeepsTheFirstPass_HoweverLateTheStop(double stopMilliseconds)
    {
        var (order, _) = PlayOrderOf(EmptyBars, out var screen);
        var session = StartedWithBars(screen, order, startBar: 1, BarMilliseconds);
        Play(session, PassOnePitch, BarMilliseconds + QuarterMilliseconds);

        var result = session.Stop(Clock(stopMilliseconds));

        Assert.Equal(1, result.NoteCount);
        Assert.Equal([(BarTicks + Quarter, PassOnePitch)], WrittenBy(result, EmptyBars));
    }

    [Fact]
    public void RoundTwoPlayingOnlyTheSecondBar_KeepsTheFirstBarOfRoundOne()
    {
        var (order, _) = PlayOrderOf(EmptyBars, out var screen);
        var session = StartedWithBars(screen, order, startBar: 1, BarMilliseconds);
        Play(session, PassOnePitch, BarMilliseconds + QuarterMilliseconds);
        Play(session, OtherBarPitch, (2 * BarMilliseconds) + QuarterMilliseconds);
        Play(session, PassTwoPitch, (4 * BarMilliseconds) + QuarterMilliseconds);

        var result = session.Stop(Clock(5 * BarMilliseconds));

        Assert.Equal(2, result.NoteCount);
        Assert.Equal([(BarTicks + Quarter, PassOnePitch), ((2L * BarTicks) + Quarter, PassTwoPitch)], WrittenBy(result, EmptyBars));
    }

    [Fact]
    public void ANoteOfRoundTwoHeldIntoTheNextBar_ReplacesThatBarToo()
    {
        var (order, _) = PlayOrderOf(EmptyBars, out var screen);
        var session = StartedWithBars(screen, order, startBar: 1, BarMilliseconds);
        Play(session, PassOnePitch, BarMilliseconds + QuarterMilliseconds);
        Play(session, OtherBarPitch, (2 * BarMilliseconds) + QuarterMilliseconds);
        session.Feed(MidiInputEvent.NoteOn(PassTwoPitch, 90, Clock(7000)));
        session.Feed(MidiInputEvent.NoteOff(PassTwoPitch, Clock(8500)));

        var result = session.Stop(Clock(5 * BarMilliseconds));

        Assert.Equal([(BarTicks + (2 * Quarter), PassTwoPitch)], WrittenBy(result, EmptyBars));
    }

    [Fact]
    public void ThreeRoundsWithTheMiddleOneSilent_KeepTheLastRound()
    {
        const string threeTimes = "\\tempo 120 . \\ro \\rc 3 :4 r r r r |";
        var (order, _) = PlayOrderOf(threeTimes, out var screen);
        var session = StartedWithBars(screen, order, startBar: 0, startMilliseconds: 0);
        Play(session, PassOnePitch, QuarterMilliseconds);
        Play(session, PassTwoPitch, (2 * BarMilliseconds) + QuarterMilliseconds);

        var result = session.Stop(Clock(3 * BarMilliseconds));

        Assert.Equal(1, result.NoteCount);
        Assert.Equal([((long)Quarter, PassTwoPitch)], WrittenBy(result, threeTimes));
    }

    [Fact]
    public void ThePedalOfRoundOne_GoesWithItsBarWhenRoundTwoPlaysThere()
    {
        var (order, _) = PlayOrderOf(EmptyBars, out var screen);
        var recorder = new RollTakeRecorder();
        recorder.Start(BarsOf(screen.Score), BarTicks, Clock(BarMilliseconds), Step, 0, RollTidying.Off, order, BarMilliseconds);
        recorder.Feed(MidiInputEvent.SustainOn(Clock(2500)));
        recorder.Feed(MidiInputEvent.SustainOff(Clock(3000)));
        recorder.Feed(MidiInputEvent.SustainOn(Clock(4500)));
        recorder.Feed(MidiInputEvent.SustainOff(Clock(5000)));
        recorder.Feed(MidiInputEvent.NoteOn(PassTwoPitch, 90, Clock(6500)));
        recorder.Feed(MidiInputEvent.NoteOff(PassTwoPitch, Clock(7000)));

        var take = recorder.Stop(Clock(5 * BarMilliseconds));

        Assert.Equal(2L * BarTicks + Quarter, Assert.Single(take.Pedals).StartTick);
    }

    [Fact]
    public void ThePedalOfRoundOne_StaysWhenRoundTwoIsSilent()
    {
        var (order, _) = PlayOrderOf(EmptyBars, out var screen);
        var recorder = new RollTakeRecorder();
        recorder.Start(BarsOf(screen.Score), BarTicks, Clock(BarMilliseconds), Step, 0, RollTidying.Off, order, BarMilliseconds);
        recorder.Feed(MidiInputEvent.SustainOn(Clock(2500)));
        recorder.Feed(MidiInputEvent.SustainOff(Clock(3000)));
        recorder.Feed(MidiInputEvent.NoteOn(PassOnePitch, 90, Clock(2500)));
        recorder.Feed(MidiInputEvent.NoteOff(PassOnePitch, Clock(3000)));

        var take = recorder.Stop(Clock(5 * BarMilliseconds));

        Assert.Equal(BarTicks + Quarter, Assert.Single(take.Pedals).StartTick);
        Assert.Single(take.Notes);
    }

    // ----- A hit just before a jump belongs to the beat that is played next -----

    private const int EarlyPitch = 36;

    private static RollTake TakeFromTheStart(
        string song, RollTidying tidying, double stopMilliseconds, params (double Down, double Up, int Velocity)[] hits)
    {
        var (order, _) = PlayOrderOf(song, out var screen);
        var recorder = new RollTakeRecorder();
        recorder.Start(BarsOf(screen.Score), 0, Clock(0), Step, 0, tidying, order, 0);
        foreach (var (down, up, velocity) in hits)
        {
            recorder.Feed(MidiInputEvent.NoteOn(EarlyPitch, velocity, Clock(down)));
            recorder.Feed(MidiInputEvent.NoteOff(EarlyPitch, Clock(up)));
        }

        return recorder.Stop(Clock(stopMilliseconds));
    }

    private static List<(long Start, int Velocity)> Places(RollTake take) => [.. take.Notes.Select(note => (note.WrittenStartTick, note.Velocity))];

    [Theory]
    [InlineData(5985, 6100, 7000)]
    [InlineData(5975, 5998, 7000)]
    [InlineData(5985, 6100, 6110)]
    public void AHitJustBeforeTheJump_IsOnTheFirstBeatOfTheRepeatedBar_AndReplacesTheEarlyHitOfRoundOne(double down, double up, double stop)
    {
        var take = TakeFromTheStart(EmptyBars, RollTidying.Light, stop, (1985, 2100, 90), (down, up, 110));

        Assert.Equal([((long)BarTicks, 110)], Places(take));
    }

    [Fact]
    public void AHitJustBeforeTheJump_WithTidyOff_KeepsItsEarlyStart()
    {
        var take = TakeFromTheStart(EmptyBars, RollTidying.Off, 7000, (5985, 6100, 110));

        var note = Assert.Single(take.Notes);
        Assert.Equal(((long)BarTicks, BarTicks - 29L), (note.WrittenStartTick, note.ExactStartTick));
    }

    [Fact]
    public void WithTwoEndings_EachEarlyHitIsOnItsOwnEnding()
    {
        const string endings = "\\tempo 120 . \\ro :4 r r r r | \\ae 1 \\rc 2 r r r r | \\ae 2 r r r r |";

        var take = TakeFromTheStart(endings, RollTidying.Light, 7000, (2005, 2100, 90), (5985, 6015, 100));

        Assert.Equal([((long)BarTicks, 90), (2L * BarTicks, 100)], Places(take));
    }

    [Fact]
    public void ABarRepeatedThreeTimes_KeepsTheFirstBeatOfTheLastRound_AndNoStartIsBelowZero()
    {
        const string threeTimes = "\\tempo 120 . \\ro \\rc 3 :4 r r r r |";

        var take = TakeFromTheStart(threeTimes, RollTidying.Off, 4500, (1985, 2100, 70), (3985, 4100, 80));

        Assert.Equal([(0L, 80)], Places(take));
        Assert.All(take.Notes, note => Assert.True(note.ExactStartTick >= 0));
    }

    [Theory]
    [InlineData(5750, 7000, 2 * BarTicks + 7 * Quarter / 2)]
    [InlineData(5970, 5999, 3 * BarTicks)]
    public void AHitThatRoundsDown_OrWithNoJumpBehindIt_StaysWhereItWas(double down, double stop, long writtenStart)
    {
        var take = TakeFromTheStart(EmptyBars, RollTidying.Off, stop, (down, down + 25, 90));

        Assert.Equal([(writtenStart, 90)], Places(take));
    }

    [Theory]
    [InlineData(Direction.JumpDaCapoAlCoda, false)]
    [InlineData(Direction.JumpDalSegnoAlCoda, true)]
    public void AtADaCapoOrDalSegnoAndAtTheCoda_AnEarlyHitIsOnTheBeatPlayedNext(Direction jumpBack, bool hasSegno)
    {
        var bars = string.Join(" | ", Enumerable.Repeat(":4 r r r r", 6));
        var score = TestSongs.FromAlphaTex($"\\tempo 120 . {bars} |");
        score.MasterBars[1].AddDirection(Direction.JumpDaCoda);
        score.MasterBars[3].AddDirection(jumpBack);
        score.MasterBars[4].AddDirection(Direction.TargetCoda);
        if (hasSegno)
        {
            score.MasterBars[1].AddDirection(Direction.TargetSegno);
        }

        var (order, playback) = PlayOrderOf(score, out var screen);
        var played = playback.PlayedBars();
        var recorder = new RollTakeRecorder();
        recorder.Start(BarsOf(screen.Score), 0, Clock(0), Step, 0, RollTidying.Light, order, 0);
        int afterTheCoda = hasSegno ? 5 : 6;
        foreach (double jump in new[] { played[4].StartMilliseconds, played[afterTheCoda].StartMilliseconds })
        {
            recorder.Feed(MidiInputEvent.NoteOn(EarlyPitch, 90, Clock(jump - 15)));
            recorder.Feed(MidiInputEvent.NoteOff(EarlyPitch, Clock(jump + 100)));
        }

        var take = recorder.Stop(Clock(played[afterTheCoda].StartMilliseconds + 500));

        long backTo = hasSegno ? BarTicks : 0;
        Assert.Equal([(backTo, 90), (4L * BarTicks, 90)], Places(take));
    }
}
