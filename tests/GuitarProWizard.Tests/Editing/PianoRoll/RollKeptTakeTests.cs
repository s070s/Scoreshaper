using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A take that cannot be written is kept and can be written again, and a recording says at its start when its first bars cannot be written.</summary>
public class RollKeptTakeTests
{
    private const int Step = 240;
    private const int Pitch = 52;
    private const string GraceInBarOne =
        "\\title \"T\" . \\track \"One\" :8 3.6{gr} :4 1.6 r r r | r r r r | \\track \"Two\" :4 r r r r | r r r r |";

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static RollRecordingTarget PlaceOf(EditorScreen screen, int track) => new(track, 0, 0, Step, false, screen.Score.Tracks[track]);

    private static RollRecordingResult TakeInBarOne(EditorScreen screen)
    {
        var session = new RollRecordingSession();
        session.Start(RollTempoMap.Steady(120), 0, 0, 0, 1000, 100, PlaceOf(screen, 0), 0, RollTidying.Light);
        session.Feed(MidiInputEvent.NoteOn(Pitch, 90, 1500));
        session.Feed(MidiInputEvent.NoteOff(Pitch, 2000));
        return session.Stop(2500);
    }

    [Fact]
    public void ARefusedTake_IsKept_WrittenToAnotherTrack_AndOneUndoTakesItBack()
    {
        var screen = Open(GraceInBarOne);
        var result = TakeInBarOne(screen);
        Assert.False(screen.Apply(result.Command!).Success);
        var kept = new RollKeptTake();

        kept.Keep(result, screen.Score);

        Assert.True(kept.HasTake);
        var before = EditTestHelper.SavedContent(screen.Score);
        var (command, problem) = kept.CommandFor(screen.Score, PlaceOf(screen, 1));
        Assert.True(command is not null, problem);
        Assert.True(screen.Apply(command!).Success);
        var note = Assert.Single(RollKeyEdits.EditedNotes(RollModel.Build(screen.Score, 1, 0)));
        Assert.Equal((960L, Pitch), (note.Start, note.Pitch));
        screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.True(kept.HasTake);
    }

    [Fact]
    public void AKeptTake_IsNotWrittenIntoAnotherSong_AndIsGoneAfterClear()
    {
        var screen = Open(GraceInBarOne);
        var kept = new RollKeptTake();
        kept.Keep(TakeInBarOne(screen), screen.Score);
        var other = Open(GraceInBarOne);

        var (command, problem) = kept.CommandFor(other.Score, PlaceOf(other, 1));

        Assert.Null(command);
        Assert.Contains("another song", problem);
        kept.Clear();
        Assert.False(kept.HasTake);
        Assert.Contains("no take", kept.CommandFor(screen.Score, PlaceOf(screen, 1)).Problem);
    }

    [Fact]
    public void TheStartOfARecording_NamesAFirstBarThatCannotBeWritten()
    {
        var screen = Open(GraceInBarOne);

        Assert.Contains("Bar 1 has a grace note", RollKeptTake.StartWarning(screen.Score, PlaceOf(screen, 0), 0));
        Assert.Equal("", RollKeptTake.StartWarning(screen.Score, PlaceOf(screen, 1), 0));
        Assert.Equal("", RollKeptTake.StartWarning(screen.Score, PlaceOf(screen, 0), 3840));
    }
}
