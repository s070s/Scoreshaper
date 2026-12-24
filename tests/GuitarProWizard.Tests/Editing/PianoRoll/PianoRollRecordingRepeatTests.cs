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

    private static (RollPlayOrder Order, EditorPlayback Playback) PlayOrderOf(string alphaTex, out EditorScreen screen)
    {
        screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
        var playback = new EditorPlayback(screen.Score);
        Assert.True(playback.TryPrepare(out _, out string problem), problem);
        return (new RollPlayOrder(playback.WrittenTickAt, playback.PlayedBars()), playback);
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

    [Fact]
    public void RunsBetween_CountsOnAfterTheLastBar()
    {
        var (order, _) = PlayOrderOf("\\tempo 120 . :4 r r r r | r r r r |", out _);

        var run = Assert.Single(order.RunsBetween(0, (2 * BarMilliseconds) + QuarterMilliseconds));

        Assert.Equal(0, run.FromTick);
        Assert.InRange(run.UntilTick, (2 * BarTicks) + Quarter - 2, (2 * BarTicks) + Quarter + 2);
    }
}
