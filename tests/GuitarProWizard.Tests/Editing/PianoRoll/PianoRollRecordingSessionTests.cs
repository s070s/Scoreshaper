using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// A recording from the first beat to the written take, with fake device events and a fake clock (FR-N06, N09, N16, N18, N23, N26, N27; BR-GH4, BR-GH12 to GH14,
/// BR-GH24). At 120 bpm a quarter note (960 ticks) is 500 ms.
/// </summary>
public class PianoRollRecordingSessionTests
{
    private const int Quarter = 960;
    private const int Step = 240;
    private const int LowE = 40;
    private const double ClockAtStart = 1000;
    private const double CountInMilliseconds = 2000;
    private const string TwoEmptyBars = "\\title \"T\" . :4 r r r r | r r r r |";

    private static readonly RollRecordingTarget Target = new(0, 0, 0, Step, false);

    /// <summary>
    /// A take that starts at tick 0 with a count-in of 2 s: the song time heard at the clock 1000 is -2000, so the first beat is at the clock 3000 (at 100 percent).
    /// </summary>
    private static RollRecordingSession Started(int speedPercent = 100, int offset = 0, RollTidying tidying = RollTidying.Light)
    {
        var session = new RollRecordingSession();
        session.Start(RollTempoMap.Steady(120), 0, 0, -CountInMilliseconds, ClockAtStart, speedPercent, Target, offset, tidying);
        return session;
    }

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static void Play(RollRecordingSession session, int key, double onClock, double offClock, int velocity = 90)
    {
        session.Feed(MidiInputEvent.NoteOn(key, velocity, onClock));
        session.Feed(MidiInputEvent.NoteOff(key, offClock));
    }

    [Fact]
    public void ATake_PlayedAfterTheCountIn_BecomesOneCommandThatWritesTheNotesAtTheirBeats()
    {
        var session = Started();
        Play(session, LowE + 12, 3000 + 500, 3000 + 1000);
        Play(session, LowE + 14, 3000 + 1000, 3000 + 1500);

        var result = session.Stop(3000 + 2000);

        Assert.NotNull(result.Command);
        Assert.Equal(2, result.NoteCount);
        var screen = Open(TwoEmptyBars);
        var before = EditTestHelper.SavedContent(screen.Score);
        Assert.True(screen.Apply(result.Command!).Success);
        var notes = RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 0, 0)).Select(note => (note.Start, note.Pitch)).ToList();
        Assert.Equal([(1L * Quarter, LowE + 12), (2L * Quarter, LowE + 14)], notes);
        Assert.Equal(1, screen.History.UndoSteps);
        screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void AKeyPressedDuringTheCountIn_IsNotPartOfTheTake()
    {
        var session = Started();
        session.Feed(MidiInputEvent.NoteOn(60, 90, 2500));
        session.Feed(MidiInputEvent.NoteOff(60, 3500));
        session.Feed(MidiInputEvent.SustainOn(2600));
        session.Feed(MidiInputEvent.SustainOff(2700));

        var result = session.Stop(5000);

        Assert.Null(result.Command);
    }

    [Fact]
    public void Stopping_WithNothingPlayed_LeavesNoUndoStep_AndSaysSo()
    {
        var session = Started();

        var result = session.Stop(4000);

        Assert.Null(result.Command);
        Assert.Contains("Nothing was played", result.Message);
        Assert.False(session.IsRecording);
        var screen = Open(TwoEmptyBars);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void AnUnpluggedKeyboard_StopsTheTake_KeepsWhatWasPlayed_AndTheReasonLeadsTheMessage()
    {
        var session = Started();
        Play(session, 60, 3500, 4000);
        session.Feed(MidiInputEvent.NoteOn(64, 100, 4200));

        var result = session.Stop(4600, "MIDI keyboard Keys was unplugged.");

        Assert.Equal("MIDI keyboard Keys was unplugged.", result.Message);
        Assert.Equal(2, result.NoteCount);
        Assert.False(session.IsRecording);
    }

    [Fact]
    public void AKeyStillHeldAtTheStop_EndsAtTheStop()
    {
        var session = Started();
        session.Feed(MidiInputEvent.NoteOn(60, 90, 3000 + 500));

        var result = session.Stop(3000 + 1500);

        var screen = Open(TwoEmptyBars);
        Assert.True(screen.Apply(result.Command!).Success);
        var note = Assert.Single(RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 0, 0)));
        Assert.Equal((long)Quarter, note.Start);
        Assert.Equal(2 * Quarter, note.SoundTicks);
    }

    [Fact]
    public void AtHalfSpeed_ARealSecondIsHalfASecondOfSong()
    {
        // The music started at the clock 1000 + 2000 / 0.5 = 5000. A note held from 1 s to 2 s after that is the song's second half-second.
        var session = Started(speedPercent: 50);
        Play(session, 60, 5000 + 1000, 5000 + 2000);

        var result = session.Stop(5000 + 3000);

        var screen = Open(TwoEmptyBars);
        Assert.True(screen.Apply(result.Command!).Success);
        var note = Assert.Single(RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 0, 0)));
        Assert.Equal((long)Quarter, note.Start);
        Assert.Equal(Quarter, note.SoundTicks);
    }

    [Fact]
    public void ATimingOffset_MovesTheTakeLater()
    {
        var session = Started(offset: 100, tidying: RollTidying.Off);
        Play(session, 60, 3000 + 500, 3000 + 1000);

        var result = session.Stop(3000 + 1500);

        var screen = Open(TwoEmptyBars);
        Assert.True(screen.Apply(result.Command!).Success);
        var performance = NotePerformances.Get(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.First(beat => beat.Notes.Count > 0).Notes[0]);
        Assert.NotNull(performance);
        // 100 ms is 192 ticks after the beat, so the exact start is 1152; the grid rounds it to 1200, 48 ticks away, and tidying is off.
        Assert.Equal(-48, performance!.OffsetTicks);
    }

    [Fact]
    public void LiveNotes_GrowWhileAKeyIsHeld_AndShowThePlayedNotes()
    {
        var session = Started();
        Play(session, 60, 3000 + 500, 3000 + 1000);
        session.Feed(MidiInputEvent.NoteOn(64, 90, 3000 + 1000));

        var early = session.LiveNotes(3000 + 1250);
        var later = session.LiveNotes(3000 + 1500);

        Assert.Equal([(60, (long)Quarter, 2L * Quarter), (64, 2L * Quarter, 2L * Quarter + 480)], early.Select(note => (note.Pitch, note.StartTick, note.EndTick)));
        Assert.Equal(2L * Quarter + 960, later.Single(note => note.Pitch == 64).EndTick);
    }

    [Fact]
    public void LiveNotes_AreEmptyWhenNoTakeRuns_AndNothingChangesInTheSong()
    {
        var session = new RollRecordingSession();

        Assert.Empty(session.LiveNotes(1000));
        Assert.Equal(new RollRecordingResult(null, ""), session.Stop(1000));
    }

    [Fact]
    public void Cancel_DropsTheTakeWithoutAResult()
    {
        var session = Started();
        Play(session, 60, 3500, 4000);

        session.Cancel();

        Assert.False(session.IsRecording);
        Assert.Equal(new RollRecordingResult(null, ""), session.Stop(5000));
    }

    [Fact]
    public void TheRecordingSettings_DefaultToNoOffsetAndLightTidying_AndKeepTheirValues()
    {
        var settings = new MidiInputSettings();

        Assert.Equal(0, settings.RecordOffsetMilliseconds);
        Assert.Equal(RollTidying.Light, settings.RecordTidying);

        var json = System.Text.Json.JsonSerializer.Serialize(
            new MidiInputSettings { RecordOffsetMilliseconds = -40, RecordTidying = RollTidying.Off }, SettingsStoreOptions);
        var back = System.Text.Json.JsonSerializer.Deserialize<MidiInputSettings>(json, SettingsStoreOptions)!;
        Assert.Equal(-40, back.RecordOffsetMilliseconds);
        Assert.Equal(RollTidying.Off, back.RecordTidying);
    }

    [Fact]
    public void AnOldSettingsFile_WithoutTheRecordingValues_LoadsTheDefaults()
    {
        var settings = System.Text.Json.JsonSerializer.Deserialize<MidiInputSettings>("{\"OnDevices\":[\"Keys\"],\"OffDevices\":[]}", SettingsStoreOptions)!;

        Assert.Equal(0, settings.RecordOffsetMilliseconds);
        Assert.Equal(RollTidying.Light, settings.RecordTidying);
        Assert.Equal(["Keys"], settings.OnDevices);
    }

    [Theory]
    [InlineData(-500, -150)]
    [InlineData(500, 150)]
    [InlineData(60, 60)]
    public void TheOffset_IsKeptBetweenMinus150And150(int asked, int kept)
    {
        Assert.Equal(kept, RollTakeRecorder.ClampOffset(asked));
    }

    private static readonly System.Text.Json.JsonSerializerOptions SettingsStoreOptions = new() { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    // ----- A key just before the first beat -----

    private static List<long> WrittenStarts(RollRecordingResult result)
    {
        var screen = Open(TwoEmptyBars);
        Assert.True(screen.Apply(result.Command!).Success);
        return [.. RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 0, 0)).Select(note => note.Start)];
    }

    [Fact]
    public void AKeyTenMillisecondsBeforeTheFirstBeat_IsKeptAndPlayedOnTheBeat()
    {
        var session = Started();
        Play(session, 60, 3000 - 10, 3000 + 500);

        Assert.Equal([0L], WrittenStarts(session.Stop(3000 + 1000)));
    }

    [Fact]
    public void AKeyFiveHundredMillisecondsBeforeTheFirstBeat_StaysOutOfTheTake()
    {
        var session = Started();
        Play(session, 60, 3000 - 500, 3000 + 500);

        Assert.Null(session.Stop(3000 + 1000).Command);
    }

    [Fact]
    public void TheEarlyWindow_CountsAfterTheTimingOffset()
    {
        // 40 ms early with an offset of +30 is 10 ms early once the offset is applied: kept. With -30 it is 70 ms early: out.
        var later = Started(offset: 30);
        Play(later, 60, 3000 - 40, 3000 + 500);
        var earlier = Started(offset: -30);
        Play(earlier, 60, 3000 - 40, 3000 + 500);

        Assert.Equal([0L], WrittenStarts(later.Stop(3000 + 1000)));
        Assert.Null(earlier.Stop(3000 + 1000).Command);
    }

    // ----- Play speed: the touch rule and the offset are real time -----

    [Fact]
    public void AtHalfSpeed_AKeyHeldThirtyRealMilliseconds_IsNotATouch()
    {
        // 30 ms of the clock are only 15 ms of song, but the 20 ms rule is about the finger, not the song.
        var session = Started(speedPercent: 50);
        Play(session, 60, 5000 + 500, 5000 + 530);

        Assert.NotNull(session.Stop(5000 + 1000).Command);
    }

    [Fact]
    public void AtFastSpeed_AKeyHeldFifteenRealMilliseconds_IsStillATouch()
    {
        // The music starts at the clock 1000 + 2000 / 1.5. 15 ms of the clock are 22.5 ms of song, yet the finger touched for under 20 ms.
        double firstBeat = ClockAtStart + (CountInMilliseconds / 1.5);
        var session = Started(speedPercent: 150);
        Play(session, 60, firstBeat + 500, firstBeat + 515);

        Assert.Null(session.Stop(firstBeat + 1000).Command);
    }

    [Fact]
    public void AtHalfSpeed_ATimingOffsetOfOneHundredMilliseconds_MovesTheNoteHundredRealMilliseconds()
    {
        // A key one real second after the beat is song time 500 ms (tick 960). 100 real ms later is 50 song ms: 96 ticks, so tick 1056 (not 1152, as a 100 ms song shift would give).
        var session = Started(speedPercent: 50, offset: 100, tidying: RollTidying.Off);
        Play(session, 60, 5000 + 1000, 5000 + 1500);

        Assert.Equal([Quarter + 96L], WrittenStarts(session.Stop(5000 + 2000)));
    }

    [Fact]
    public void AtFastSpeed_ATimingOffsetOfOneHundredFiftyMilliseconds_MovesTheNoteByAsMuchSongTimeAsTheClockRunsFaster()
    {
        // A key one real second after the beat is song time 1500 ms (tick 2880). +150 real ms is 225 song ms (432 ticks): tick 3312 (not 3168, as a 150 ms song shift would give).
        double firstBeat = ClockAtStart + (CountInMilliseconds / 1.5);
        var session = Started(speedPercent: 150, offset: 150, tidying: RollTidying.Off);
        Play(session, 60, firstBeat + 1000, firstBeat + 1200);

        Assert.Equal([3312L], WrittenStarts(session.Stop(firstBeat + 2000)));
    }

    // ----- The track of the take -----

    private const string TwoTracks = "\\title \"T\" \\track \"A\" :4 r r r r | \\track \"B\" :4 r r r r |";

    private static RollRecordingResult TakeOnSecondTrack(EditorScreen screen)
    {
        var session = new RollRecordingSession();
        var target = new RollRecordingTarget(1, 0, 0, Step, false, screen.Score.Tracks[1]);
        session.Start(RollTempoMap.Steady(120), 0, 0, -CountInMilliseconds, ClockAtStart, 100, target, 0, RollTidying.Light);
        Play(session, 60, 3000 + 500, 3000 + 1000);
        return session.Stop(3000 + 1500);
    }

    [Fact]
    public void ATake_WhoseTrackMovedDuringTheRecording_IsWrittenIntoThatTrackNotItsNeighbour()
    {
        var screen = Open(TwoTracks);
        var result = TakeOnSecondTrack(screen);
        var moved = screen.Score.Tracks[1];
        screen.Score.Tracks.RemoveAt(1);
        screen.Score.Tracks.Insert(0, moved);

        var (command, problem) = result.CommandIn(screen.Score);

        Assert.Equal("", problem);
        Assert.Equal(0, command!.TrackIndex);
        Assert.True(screen.Apply(command).Success);
        Assert.Single(RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 0, 0)));
        Assert.Empty(RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 1, 0)));
    }

    [Fact]
    public void ATake_WhoseTrackIsGone_IsNotWritten_AndSaysWhy()
    {
        var screen = Open(TwoTracks);
        var result = TakeOnSecondTrack(screen);
        screen.Score.Tracks.RemoveAt(1);

        var (command, problem) = result.CommandIn(screen.Score);

        Assert.Null(command);
        Assert.Equal(RollRecordingResult.TrackGoneSentence, problem);
    }

    [Fact]
    public void ATake_OfAnotherSong_IsNotWrittenIntoTheSongThatIsOpenNow()
    {
        var recorded = Open(TwoTracks);
        var result = TakeOnSecondTrack(recorded);
        var opened = Open(TwoTracks);

        var (command, problem) = result.CommandIn(opened.Score);

        Assert.Null(command);
        Assert.NotEqual("", problem);
    }

    /// <summary>A take over a song that plays: it starts at tick 0 with the music, the clock at 1000, and follows the song's own time map.</summary>
    private static (EditorTransport Transport, RollRecordingSession Session) RecordingOver(EditorScreen screen)
    {
        var transport = new EditorTransport(screen);
        transport.Begin();
        var session = new RollRecordingSession();
        var target = new RollRecordingTarget(0, 0, 0, Step, false, screen.Score.Tracks[0]);
        session.Start(RollTempoMap.Steady(120), 0, 0, 0, ClockAtStart, 100, target, 0, RollTidying.Off, transport.PlayOrderForTake());
        return (transport, session);
    }

    private static List<(long Start, int Pitch)> Written(EditorScreen screen, RollRecordingResult result)
    {
        var (command, problem) = result.CommandIn(screen.Score);
        Assert.True(command is not null, $"{problem} {result.Message}");
        Assert.True(screen.Apply(command).Success);
        return [.. RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 0, 0)).Select(note => (note.Start, note.Pitch)).OrderBy(note => note.Start)];
    }

    [Fact]
    public void AVolumeChangeDuringATake_KeepsTheNotesBeforeAndAfterIt()
    {
        var screen = Open(TwoEmptyBars);
        var (transport, session) = RecordingOver(screen);
        Play(session, 52, ClockAtStart + 500, ClockAtStart + 900);
        Assert.True(screen.Apply(new SetTrackVolumeCommand(screen.Mixer, 0, 50)).Success);
        Play(session, 54, ClockAtStart + 1000, ClockAtStart + 1400);

        var result = session.Stop(ClockAtStart + 1500);

        Assert.Equal([(1L * Quarter, 52), (2L * Quarter, 54)], Written(screen, result));
        transport.Dispose();
    }

    [Fact]
    public void AFretTypedDuringATake_KeepsTheNotesPlayedBeforeIt()
    {
        var screen = Open(TwoEmptyBars);
        var (transport, session) = RecordingOver(screen);
        Play(session, 52, ClockAtStart + 500, ClockAtStart + 900);
        Assert.True(screen.Apply(new SetFretCommand(new BeatPosition(0, 0, 1, 0, 0), 1, 3)).Success);

        var result = session.Stop(ClockAtStart + 1500);

        Assert.Equal([(1L * Quarter, 52), (4L * Quarter, 43)], Written(screen, result));
        transport.Dispose();
    }

    [Fact]
    public void ABarInsertedBeforeATake_MovesTheTakeByOneBar()
    {
        var screen = Open(TwoEmptyBars);
        var (transport, session) = RecordingOver(screen);
        Play(session, 52, ClockAtStart + 500, ClockAtStart + 900);
        Assert.True(screen.Apply(new InsertBarsCommand(0, 1)).Success);

        var result = session.Stop(ClockAtStart + 1500);

        Assert.Equal([(5L * Quarter, 52)], Written(screen, result));
        transport.Dispose();
    }

    [Fact]
    public void ADeletedBar_TakesItsNotesOfTheTakeWithIt_AndTheLaterOnesMoveUp()
    {
        var screen = Open(TwoEmptyBars);
        var (transport, session) = RecordingOver(screen);
        Play(session, 52, ClockAtStart + 500, ClockAtStart + 900);
        Play(session, 54, ClockAtStart + 2500, ClockAtStart + 2900);
        Assert.True(screen.Apply(new DeleteBarsCommand(0, 0)).Success);

        var result = session.Stop(ClockAtStart + 3000);

        Assert.Equal([(1L * Quarter, 54)], Written(screen, result));
        transport.Dispose();
    }

    // Why recording waits for the sounds: a song that is not playing yet says it hears 0, and the take would then begin a minute from now.
    [Fact]
    public void AHeardTimeOfZeroForAStartAtOneMinute_ThrowsTheKeysAwayAsCountIn()
    {
        var session = new RollRecordingSession();
        session.Start(RollTempoMap.Steady(120), 0, 60000, 0, ClockAtStart, 100, Target, 0, RollTidying.Light);
        Play(session, 60, ClockAtStart + 1000, ClockAtStart + 1500);

        var result = session.Stop(ClockAtStart + 2000);

        Assert.Null(result.Command);
    }

    // ----- A pedal pressed in the count-in (R1-U07-011) -----

    private const string KeysBars = "\\title \"T\" . \\track \"Keys\" \\instrument 0 :4 r r r r | r r r r |";

    private static List<(long Start, long? End)> PedalsAfter(RollRecordingResult result)
    {
        var screen = Open(KeysBars);
        Assert.True(screen.Apply(result.Command!).Success);
        return [.. RollSustainPedals.SpansOf(screen.Score, 0, 0, RollTimeMap.From(screen.Score)).Select(span => (span.Start, span.End))];
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public void APedalPressedInTheCountInAndHeld_CountsFromTheStartOfTheTake(int offset)
    {
        var session = Started(offset: offset);
        session.Feed(MidiInputEvent.SustainOn(2000));
        Play(session, 60, 3000 + 500, 3000 + 1000);
        session.Feed(MidiInputEvent.SustainOff(3000 + 2000));

        var pedal = Assert.Single(PedalsAfter(session.Stop(3000 + 2500)));

        Assert.Equal(0, pedal.Start);
    }

    [Theory]
    [InlineData(2500)]
    [InlineData(2980)]
    public void APedalLiftedBeforeTheStart_IsForgotten(double liftedAt)
    {
        var session = Started();
        session.Feed(MidiInputEvent.SustainOn(2000));
        session.Feed(MidiInputEvent.SustainOff(liftedAt));
        Play(session, 60, 3000 + 500, 3000 + 1000);

        Assert.Empty(PedalsAfter(session.Stop(3000 + 2500)));
    }
}
