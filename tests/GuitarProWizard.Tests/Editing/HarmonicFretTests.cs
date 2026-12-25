using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R2-B15-003: a new fret on a natural harmonic moves the harmonic, or makes the note plain where nothing rings.</summary>
public class HarmonicFretTests
{
    private const string Natural = "\\title \"T\" . :4 12.1{nh} 0.6 0.6 0.6 |";
    private const int HighestString = 6;
    private const int OpenHighE = 64;

    private static readonly BeatPosition FirstBeat = new(0, 0, 0, 0, 0);

    private static Note NoteOf(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];

    private static IEditCommand Command(string way, int fret) => way == "set"
        ? new SetFretCommand(FirstBeat, HighestString, fret)
        : MoveNoteCommand.ToFret(FirstBeat, HighestString, fret);

    [Theory]
    [InlineData("set", 7, HarmonicType.Natural, 19)]
    [InlineData("move", 7, HarmonicType.Natural, 19)]
    [InlineData("set", 6, HarmonicType.Natural, 34)]
    [InlineData("set", 11, HarmonicType.None, 11)]
    [InlineData("move", 11, HarmonicType.None, 11)]
    public void ANewFret_IsDrawnAndSoundedAsThatFret(string way, int fret, HarmonicType kind, int aboveOpen)
    {
        var score = TestSongs.FromAlphaTex(Natural);

        EditTestHelper.AssertUndoAndRedo(score, Command(way, fret));
        Assert.True(Command(way, fret).Apply(score).Success);

        var reopened = NoteOf(TestSongs.RoundTrip(score));
        Assert.Equal((fret, kind, OpenHighE + aboveOpen), ((int)NoteOf(score).Fret, NoteOf(score).HarmonicType, (int)NoteOf(score).RealValue));
        Assert.Equal((fret, kind, OpenHighE + aboveOpen), ((int)reopened.Fret, reopened.HarmonicType, (int)reopened.RealValue));
    }

    [Fact]
    public void AnArtificialHarmonic_KeepsItsTouchPlace()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 5.1{ah 12} 0.6 0.6 0.6 |");
        double value = NoteOf(score).HarmonicValue;

        Assert.True(Command("set", 7).Apply(score).Success);

        Assert.Equal((HarmonicType.Artificial, value, 7), (NoteOf(score).HarmonicType, NoteOf(score).HarmonicValue, (int)NoteOf(score).Fret));
    }
}
