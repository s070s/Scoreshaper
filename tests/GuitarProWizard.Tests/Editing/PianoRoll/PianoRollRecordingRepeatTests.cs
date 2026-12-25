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
    private static RollRecordingSession Started(RollPlayOrder order, int startBar, double startMilliseconds)
    {
        var session = new RollRecordingSession();
        session.Start(
            RollTempoMap.Steady(120), startBar * BarTicks, startMilliseconds, startMilliseconds, startMilliseconds - ClockBeforeSongTime, 100, Target, 0, RollTidying.Off, order);
        return session;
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
    public void AKeyHeldAcrossTheJumpBack_IsLeftOutOfTheTake()
    {
        var (order, _) = PlayOrderOf(EmptyBars, out _);
        var session = Started(order, startBar: 2, startMilliseconds: 2 * BarMilliseconds);
        session.Feed(MidiInputEvent.NoteOn(PassOnePitch, 90, Clock((3 * BarMilliseconds) - QuarterMilliseconds)));
        session.Feed(MidiInputEvent.NoteOff(PassOnePitch, Clock((3 * BarMilliseconds) + QuarterMilliseconds)));
        Play(session, PassTwoPitch, (3 * BarMilliseconds) + (2 * QuarterMilliseconds));

        var result = session.Stop(Clock((3 * BarMilliseconds) + (3 * QuarterMilliseconds)));

        // The held key starts in the last beat of a bar and ends in the second pass of the earlier bar: it has no length in the written order.
        Assert.Equal(1, result.NoteCount);
        Assert.Equal([(BarTicks + (2 * Quarter), PassTwoPitch)], WrittenBy(result, EmptyBars));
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
}
