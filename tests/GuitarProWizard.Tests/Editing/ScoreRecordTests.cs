using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// SS-ED4-MIDIKEY-RECORD: a take recorded in the score. The take is the roll's own (RollRecordingSession and RollRecordTakeCommand) with the score's cursor as its target and the
/// length box as its grid; the events are fed by hand. At 120 bpm a quarter note (960 ticks) is 500 ms.
/// </summary>
public class ScoreRecordTests
{
    private const int Quarter = 960;
    private const double ClockAtStart = 1000;
    private const double CountInMilliseconds = 2000;
    private const double FirstBeatClock = ClockAtStart + CountInMilliseconds;
    private const int HighE = 64;
    private const int LowE = 40;
    private const string FullBars = "\\title \"T\" . \\track \"G\" :4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | \\track \"K\" \\instrument 0 :4 c4 c4 c4 c4 | c4 c4 c4 c4 | c4 c4 c4 c4 |";
    private const string DrumSong = "\\title \"T\" . \\track \"D\" \\instrument percussion :4 36 36 36 36 | 36 36 36 36 |";

    private static EditorScreen Open(string song = FullBars) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    /// <summary>A take from tick 0 with a count-in of 2 s: the song time heard at the clock 1000 is -2000, so the first beat is at the clock 3000.</summary>
    private static RollRecordingSession Started(EditorScreen screen, int offset = 0, RollTidying tidying = RollTidying.Light)
    {
        var session = new RollRecordingSession();
        session.Start(RollTempoMap.From(screen.Score, RollTimeMap.From(screen.Score)), 0, 0, -CountInMilliseconds, ClockAtStart, 100, MidiKeyEntry.TargetFor(screen), offset, tidying);
        return session;
    }

    private static void Play(RollRecordingSession session, int key, double onClock, double offClock, int velocity = 90)
    {
        session.Feed(MidiInputEvent.NoteOn(key, velocity, onClock));
        session.Feed(MidiInputEvent.NoteOff(key, offClock));
    }

    private static List<(long Start, int Pitch)> NotesOf(EditorScreen screen, int track) =>
        [.. RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, track, 0)).Select(note => (note.Start, note.Pitch))];

    private static List<Note> NotesOfBar(EditorScreen screen, int bar) =>
        [.. screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.SelectMany(beat => beat.Notes)];

    // ----- Where the take goes -----

    [Theory]
    [InlineData(Duration.Quarter, 960)]
    [InlineData(Duration.Eighth, 480)]
    [InlineData(Duration.Sixteenth, 240)]
    public void TheTakeGoesToTheTrackOfTheCursor_AndItsGridIsTheStepOfTheLengthBox(Duration length, int stepTicks)
    {
        var screen = Open();
        screen.Cursor.NextTrack();
        screen.Entry.SetLength(length);

        var target = MidiKeyEntry.TargetFor(screen);

        Assert.Equal(1, target.TrackIndex);
        Assert.Equal(0, target.StaffIndex);
        Assert.Equal(screen.Cursor.ActiveVoice, target.VoiceIndex);
        Assert.Equal(stepTicks, target.GridStepTicks);
        Assert.Same(screen.Score.Tracks[1], target.Track);
    }

    // ----- Rounding, replacing and undo -----

    [Fact]
    public void TheTake_IsRoundedToTheLengthBoxGrid_AndKeepsTheVelocityOfTheKey()
    {
        var screen = Open();
        screen.Entry.SetLength(Duration.Eighth);
        var session = Started(screen);

        // 590 ms after the first beat (1133 ticks, nearest eighth line is 960): the written (notated) position is the eighth grid line at 500 ms, the second quarter; the played timing is kept as the offset.
        Play(session, LowE + 12, FirstBeatClock + 590, FirstBeatClock + 990, velocity: 77);
        var result = session.Stop(FirstBeatClock + 1900);

        Assert.True(screen.Apply(result.CommandIn(screen.Score).Command!).Success);
        var note = NotesOfBar(screen, 0).Single(candidate => (int)candidate.RealValue == LowE + 12);
        Assert.Equal(Quarter, note.Beat.PlaybackStart);
        Assert.Equal(77, NotePerformances.Get(note)?.Velocity);
    }

    [Fact]
    public void TheTake_ReplacesTheNotesOfTheActiveTrackInTheTimeItRecorded_AndNoOtherTrack()
    {
        var screen = Open();
        var keysBefore = NotesOf(screen, 1);
        var session = Started(screen);

        // One bar of the take: bar 0 of the guitar is replaced by the one note played; bars 1 and 2 stay.
        Play(session, HighE, FirstBeatClock + 500, FirstBeatClock + 1000);
        var result = session.Stop(FirstBeatClock + 1900);
        Assert.True(screen.Apply(result.CommandIn(screen.Score).Command!).Success);

        var guitar = NotesOf(screen, 0);
        Assert.Equal([(Quarter, HighE)], guitar.Where(note => note.Start < 4L * Quarter));
        Assert.Equal(8, guitar.Count(note => note.Start >= 4L * Quarter));
        Assert.Equal(keysBefore, NotesOf(screen, 1));
    }

    [Fact]
    public void TheWholeTake_IsOneUndoStep_AndUndoPutsTheSongBack()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);
        var session = Started(screen);

        Play(session, HighE, FirstBeatClock, FirstBeatClock + 450);
        Play(session, HighE + 2, FirstBeatClock + 500, FirstBeatClock + 950);
        Play(session, HighE + 4, FirstBeatClock + 1000, FirstBeatClock + 1450);
        var result = session.Stop(FirstBeatClock + 1900);
        Assert.Equal(3, result.NoteCount);

        Assert.True(screen.Apply(result.CommandIn(screen.Score).Command!).Success);
        var recorded = EditTestHelper.SavedContent(screen.Score);

        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.True(before.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));
        Assert.True(screen.Redo().Success);
        Assert.True(recorded.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));
    }

    [Fact]
    public void TidyTakes_PutsANoteClosePastABeatExactlyOnIt_AndOffKeepsTheTimingAsPlayed()
    {
        var light = Open();
        var off = Open();
        var lightSession = Started(light, tidying: RollTidying.Light);
        var offSession = Started(off, tidying: RollTidying.Off);

        // 20 ms late: close to the grid line, so Light sounds it exactly on it.
        Play(lightSession, HighE, FirstBeatClock + 20, FirstBeatClock + 480);
        Play(offSession, HighE, FirstBeatClock + 20, FirstBeatClock + 480);

        Assert.True(light.Apply(lightSession.Stop(FirstBeatClock + 1900).CommandIn(light.Score).Command!).Success);
        Assert.True(off.Apply(offSession.Stop(FirstBeatClock + 1900).CommandIn(off.Score).Command!).Success);
        var lightNote = NotesOfBar(light, 0).Single(note => (int)note.RealValue == HighE);
        var offNote = NotesOfBar(off, 0).Single(note => (int)note.RealValue == HighE);

        Assert.Equal(0, NotePerformances.Get(lightNote)?.OffsetTicks ?? 0);
        Assert.NotEqual(0, NotePerformances.Get(offNote)?.OffsetTicks ?? 0);
    }

    // ----- Count-in -----

    [Fact]
    public void AKeyPressedInTheCountIn_IsNotPartOfTheTake()
    {
        var screen = Open();
        var session = Started(screen);

        Play(session, HighE, ClockAtStart + 500, ClockAtStart + 900);
        var result = session.Stop(FirstBeatClock + 1000);

        Assert.Null(result.Command);
        Assert.Contains("Nothing was played", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    // ----- Refusals -----

    [Fact]
    public void ANoteNoStringCanPlay_RefusesTheWholeTake_AndTheSongStaysAsItWas()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);
        var session = Started(screen);

        Play(session, HighE, FirstBeatClock, FirstBeatClock + 450);
        Play(session, 20, FirstBeatClock + 500, FirstBeatClock + 950);
        var result = session.Stop(FirstBeatClock + 1900);

        var applied = screen.Apply(result.CommandIn(screen.Score).Command!);

        Assert.False(applied.Success);
        Assert.NotEmpty(applied.Message);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.True(before.SequenceEqual(EditTestHelper.SavedContent(screen.Score)));
    }

    [Fact]
    public void OnADrumTrack_TheKeysAreDrums_AndAKeyOfNoDrumIsLeftOutWithAPlainNotice()
    {
        var screen = Open(DrumSong);
        var list = screen.Score.Tracks[0].PercussionArticulations;
        list.Clear();
        list.Add(new InstrumentArticulation { OutputMidiNumber = 36 });
        list.Add(new InstrumentArticulation { OutputMidiNumber = 38 });
        var session = Started(screen);

        Play(session, 38, FirstBeatClock + 500, FirstBeatClock + 900);
        Play(session, 70, FirstBeatClock + 1000, FirstBeatClock + 1400);
        var result = session.Stop(FirstBeatClock + 1900);
        var command = result.CommandIn(screen.Score).Command!;

        Assert.True(screen.Apply(command).Success);
        var hits = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(MusicReader.SoundingPitch).ToList();
        Assert.Contains(38, hits);
        Assert.DoesNotContain(70, hits);
        Assert.Contains("1 hit was left out: this track has no drum for MIDI key 70.", command.Notice);
        Assert.Equal(1, screen.History.UndoSteps);
    }
}
