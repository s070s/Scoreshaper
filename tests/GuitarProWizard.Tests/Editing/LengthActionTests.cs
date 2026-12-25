using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The one-click length actions: split a note in two, join notes in a row, clear a bar.</summary>
public class LengthActionTests
{
    private static List<BeatPosition> At(params int[] beats) => beats.Select(beat => Beat(0, beat)).ToList();

    [Fact]
    public void Split_MakesTwoNotesOfHalfTheLengthWithTheSamePitches()
    {
        AssertProven(Song("0.6 2.6 3.6 0.6 |"), () => new SplitCommand(At(1)), "0.6.4 2.6.8 2.6.8 3.6.4 0.6.4 |");
        AssertProven(Song("(0.6 2.5).2 3.6.4 0.6.4 |"), () => new SplitCommand(At(0)), "(0.6 2.5).4 (0.6 2.5).4 3.6.4 0.6.4 |");
        AssertProven(Song("0.6.4{d} 2.6.8 3.6.2 |"), () => new SplitCommand(At(0)), "0.6.8{d} 0.6.8{d} 2.6.8 3.6.2 |");
        AssertProven(Song("0.6 2.6 3.6 0.6 |"), () => new SplitCommand(At(0, 3)), "0.6.8 0.6.8 2.6.4 3.6.4 0.6.8 0.6.8 |");
    }

    [Fact]
    public void Split_ASixtyFourthIsRefused()
    {
        AssertRefused(Song("0.6.64 |"), new SplitCommand(At(0)), "This note is already a 1/64 note, the shortest length, so it cannot be split.");
    }

    [Fact]
    public void Join_MakesOneNoteOfTheFirstNotesPitchesForTheTimeOfThemAll()
    {
        AssertProven(Song("0.6 2.6 3.6 0.6 |"), () => new JoinCommand(At(0, 1)), "0.6.2 3.6.4 0.6.4 |");
        AssertProven(Song("0.6 2.6 3.6 0.6 |"), () => new JoinCommand(At(0, 1, 2)), "0.6.2{d} 0.6.4 |");
        AssertProven(Song("r 2.6 3.6 0.6 |"), () => new JoinCommand(At(0, 1)), "r.2 3.6.4 0.6.4 |");
        // Five eighths: no single length writes that time, so a half is tied to an eighth.
        AssertProven(Song("0.6.8 2.6.8 3.6.8 5.6.8 7.6.8 r.8 r.4 |"), () => new JoinCommand(At(0, 1, 2, 3, 4)), "0.6.2 -.6.8 r.8 r.4 |");
    }

    [Fact]
    public void Join_KeepsTheTiesItNeedNotCut()
    {
        // Held from the bar before: the joined note starts where it did.
        AssertProven(Song("0.6 0.6 0.6 3.6 | -.6 5.6 7.6 8.6 |"), () => new JoinCommand([Beat(1, 0), Beat(1, 1)]), "0.6 0.6 0.6 3.6 | -.6.2 7.6.4 8.6.4 |");
        AssertProven(Song("3.6 -.6 -.6 5.6 |"), () => new JoinCommand(At(0, 1)), "3.6.2 -.6.4 5.6.4 |");
        AssertProven(Song("3.6.8 -.6.8 -.6.8 -.6.8 -.6.8 -.6.8 r.4 |"), () => new JoinCommand(At(0, 1, 2, 3, 4)), "3.6.2 -.6.8 -.6.8 r.4 |");
        // A tied note that is selected but not joined keeps its tie.
        AssertProven(Song("0.6 0.6 3.6 -.6 |"), () => new JoinCommand(At(0, 1, 3)), "0.6.2 3.6.4 -.6.4 |");
    }

    [Fact]
    public void Join_ANoteAfterTheRunThatWasTiedToAnotherPitchIsStruck()
    {
        AssertProven(Song("0.6 3.6 -.6 5.6 |"), () => new JoinCommand(At(0, 1)), "0.6.2 3.6.4 5.6.4 |");
    }

    [Fact]
    public void Join_NeedsTwoOrMoreBeatsInARow()
    {
        const string sentence = "Select two or more notes or rests in a row, in one bar, to join them.";
        AssertRefused(Song("0.6 2.6 3.6 0.6 |"), new JoinCommand(At(0, 2)), sentence);
        AssertRefused(Song("0.6 2.6 3.6 0.6 |"), new JoinCommand(At(1)), sentence);
    }

    [Fact]
    public void ClearBars_EmptiesTheOtherVoicesOfTheBar()
    {
        string song = Song("0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | \\voice 7.5.1 | 9.5.1 |");
        AssertProven(song, () => new ClearBarsCommand(At(0)), "r.1 | 0.6.4 2.6.4 3.6.4 5.6.4 | \\voice | 9.5.1 |");

        var score = TestSongs.FromAlphaTex(song);
        Assert.True(new ClearBarsCommand(At(0)).Apply(score).Success);

        var secondVoice = score.Tracks[0].Staves[0].Bars[0].Voices[1];
        Assert.True(secondVoice.Beats.All(beat => beat.IsEmpty));
    }
}
