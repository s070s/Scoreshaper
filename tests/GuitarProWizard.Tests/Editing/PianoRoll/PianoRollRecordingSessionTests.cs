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
}
