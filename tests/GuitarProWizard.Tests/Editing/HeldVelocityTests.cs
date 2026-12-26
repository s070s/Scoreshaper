using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A note that is struck after its tie is taken off keeps the exact loudness of the note it was held from.</summary>
public class HeldVelocityTests
{
    private const int Soft = 40;

    private static Note NoteAt(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes[0];

    private static Score SoftSong(string bars)
    {
        var score = TestSongs.FromAlphaTex(Song(bars));
        NotePerformances.Set(NoteAt(score, 0, 0), new NotePerformance(Velocity: Soft));
        return score;
    }

    private static IEditCommand CommandFor(string way) => way switch
    {
        "remove tie" => new UntieCommand([Beat(0, 1)]),
        "typed fret" => new SetFretCommand(Beat(0, 0), LowestString, 5),
        "delete first" => new DeleteSelectionCommand([new SelectedItem(Beat(0, 0), null)]),
        _ => new SetLengthCommand([Beat(0, 0)], Duration.Eighth),
    };

    [Theory]
    [InlineData("remove tie")]
    [InlineData("typed fret")]
    [InlineData("delete first")]
    [InlineData("shorter")]
    public void TheStruckNoteKeepsTheLoudness_AndUndoTakesItAwayAgain(string way)
    {
        var score = SoftSong("1.6 -.6 3.6 4.6 |");
        var held = NoteAt(score, 0, 1);

        var result = CommandFor(way).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.False(held.IsTieDestination);
        Assert.Equal(Soft, NotePerformances.Get(held)?.Velocity);
        EditTestHelper.AssertUndoRestoresBytes(SoftSong("1.6 -.6 3.6 4.6 |"), CommandFor(way));
    }

    [Fact]
    public void ATieOfThreeCutInTheMiddle_GivesTheLoudnessToTheStruckPartOnly()
    {
        var score = SoftSong("1.6 -.6 -.6 4.6 |");

        Assert.True(new UntieCommand([Beat(0, 1)]).Apply(score).Success);

        Assert.Equal(Soft, NotePerformances.Get(NoteAt(score, 0, 1))?.Velocity);
        Assert.Null(NotePerformances.Get(NoteAt(score, 0, 2))?.Velocity);
    }

    [Fact]
    public void AHeldNoteWithoutAnExactLoudnessGetsNone()
    {
        var score = TestSongs.FromAlphaTex(Song("1.6 -.6 3.6 4.6 |"));

        Assert.True(new UntieCommand([Beat(0, 1)]).Apply(score).Success);

        Assert.Null(NotePerformances.Get(NoteAt(score, 0, 1))?.Velocity);
    }

    [Fact]
    public void DeletingTheBarItIsHeldOutOf_KeepsTheLoudness_AndUndoTakesItAway()
    {
        var score = SoftSong("1.6.1 | -.6.1 |");
        var held = NoteAt(score, 1, 0);
        var command = new DeleteBarsCommand(0, 0);

        Assert.True(command.Apply(score).Success);
        Assert.Equal(Soft, NotePerformances.Get(held)?.Velocity);
        command.Undo(score);

        Assert.Null(NotePerformances.Get(held)?.Velocity);
    }

    [Fact]
    public void TheNoteADuplicatedSectionStrikesAgain_HasTheLoudnessOfItsFirstNote()
    {
        var score = SoftSong("1.6.1 | \\section \"A\" -.6.1 |");

        var result = new DuplicateSectionCommand(1).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.False(NoteAt(score, 2, 0).IsTieDestination);
        Assert.Equal(Soft, NotePerformances.Get(NoteAt(score, 2, 0))?.Velocity);
    }
}
