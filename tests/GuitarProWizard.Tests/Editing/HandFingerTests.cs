using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Left-hand finger numbers belong to a hand shape: they go when the notes are played in another shape.</summary>
public class HandFingerTests
{
    private const int Quarter = 960;
    private const string Fretted = "(5.6 7.5 7.4).4 r r r |";
    private const string OpenAm = "(0.5 2.4 2.3 1.2 0.1).4 r r r |";

    private static Score Fingered(string bars)
    {
        var score = TestSongs.FromAlphaTex(Song(bars));
        foreach (var note in ScoreFacts.AllNotes(score).Where(note => note.Fret > 0))
        {
            note.LeftHandFinger = Fingers.MiddleFinger;
        }

        return score;
    }

    private static int FingerCount(Score score) => ScoreFacts.AllNotes(score).Count(note => note.LeftHandFinger != Fingers.Unknown);

    private static TransposeSelectionCommand TwoUp() => new([new SelectedItem(Beat(0, 0), null)], 2);

    [Fact]
    public void AShapeWithoutOpenStrings_KeepsItsFingers()
    {
        var score = Fingered(Fretted);

        var result = TwoUp().Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(3, FingerCount(score));
        Assert.DoesNotContain("finger", result.Message);
    }

    [Fact]
    public void AnOpenChordMovedUp_LosesItsFingers_AndUndoGivesThemBack()
    {
        var score = Fingered(OpenAm);
        var command = TwoUp();

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(0, FingerCount(score));
        Assert.Contains("3 finger numbers were taken off, because the notes are played in another place now.", result.Message);
        command.Undo(score);
        Assert.Equal(3, FingerCount(score));
    }

    [Fact]
    public void ACapoThatPutsAFrettedNoteOnAnOpenString_TakesItsFinger()
    {
        var score = Fingered("2.4.4 r r r |");
        var command = new SetTuningCommand(0, [40, 45, 50, 55, 59, 64], 2, TuningKeep.Sound);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(0, FingerCount(score));
        Assert.Contains("1 finger number was taken off", result.Message);
        command.Undo(score);
        Assert.Equal(1, FingerCount(score));
    }

    [Fact]
    public void Process_TakesTheFingerToo_AndSaysSo()
    {
        var score = Fingered("2.4.4 r r r |");

        var warnings = Repitcher.Apply(score, new PitchPlan { Semitones = -2 });

        Assert.Equal(0, FingerCount(score));
        Assert.Contains(warnings, warning => warning.Contains("1 finger number was taken off"));
    }

    [Fact]
    public void ANoteThatGoesToAnotherString_LosesItsFinger()
    {
        var score = Fingered("5.6.4 r r r |");

        var result = MoveNoteCommand.ToOtherString(Beat(0, 0), 1, 2, 3).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(0, FingerCount(score));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 1)]
    public void ATypedOrMovedFret_TakesTheFingerOnlyWhenTheStringIsOpen(int fret, int fingers)
    {
        IEditCommand[] commands = [new SetFretCommand(Beat(0, 0), 1, fret), MoveNoteCommand.ToFret(Beat(0, 0), 1, fret), new SetPitchCommand(Beat(0, 0), 40 + fret, 1)];
        foreach (var command in commands)
        {
            var score = Fingered("4.6.4 r r r |");

            Assert.True(command.Apply(score).Success);

            Assert.Equal(fingers, FingerCount(score));
            command.Undo(score);
            Assert.Equal(1, FingerCount(score));
        }
    }

    [Theory]
    [InlineData(Fretted, 3)]
    [InlineData(OpenAm, 0)]
    public void APianoRollMoveOfAChord_FollowsTheSameRule(string bars, int fingers)
    {
        var score = Fingered(bars);
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        var notes = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes.ToList();
        var items = notes.Select(note => new SelectedItem(Beat(0, 0), (int)note.String)).ToList();
        var changes = notes.Select((note, index) => new RollNoteChange(0, Quarter, Quarter, (int)note.RealValue + 2, items[index], (int)note.String)).ToList();
        var move = new RollChangeCommand(0, 0, 0, items, changes, "Move");

        var result = screen.Apply(move);

        Assert.True(result.Success, result.Message);
        Assert.Equal(fingers, FingerCount(score));
        Assert.Equal(fingers == 0, move.Notice.Contains("3 finger numbers were taken off"));
        Assert.True(screen.Undo().Success);
        Assert.Equal(3, FingerCount(score));
    }
}
