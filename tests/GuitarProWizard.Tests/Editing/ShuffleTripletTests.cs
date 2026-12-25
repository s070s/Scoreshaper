using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R7-H10-001: a triplet of unequal notes (quarter and eighth) is written with the score tools.</summary>
public class ShuffleTripletTests
{
    private static List<BeatPosition> At(params int[] beats) => [.. beats.Select(beat => Beat(0, beat))];

    [Theory]
    [InlineData("0.6.4 2.6.8 r.8 r.2 |", 2, "0.6.4{tu 3} 2.6.8{tu 3} r.8 r.8 r.2 |")]
    [InlineData("0.6.8 2.6.4 r.8 r.2 |", 2, "0.6.8{tu 3} 2.6.4{tu 3} r.8 r.8 r.2 |")]
    [InlineData("0.6.8{d} 2.6.16 3.6.8 r.8 r.2 |", 3, "0.6.8{d tu 3} 2.6.16{tu 3} 3.6.8{tu 3} r.8 r.8 r.2 |")]
    public void Triplet_OfUnequalNotes_IsMadeAndRemovedAgain(string song, int count, string expected)
    {
        var selected = At([.. Enumerable.Range(0, count)]);
        AssertProven(Song(song), () => new TupletCommand(selected, 3, 2), expected);

        var score = TestSongs.FromAlphaTex(Song(song));
        Assert.True(new TupletCommand(selected, 3, 2).Apply(score).Success);
        EditTestHelper.AssertSavedAs(score, new RemoveTupletCommand(At(0)), Song(song));
    }

    [Fact]
    public void Triplet_TwoUnequalGroupsInARow()
    {
        const string song = "0.6.4 2.6.8 3.6.4 5.6.8 r.4 |";
        AssertProven(Song(song), () => new TupletCommand(At(0, 1, 2, 3), 3, 2), "0.6.4{tu 3} 2.6.8{tu 3} r.8 3.6.4{tu 3} 5.6.8{tu 3} r.8 r.4 |");

        var score = TestSongs.FromAlphaTex(Song(song));
        Assert.True(new TupletCommand(At(0, 1, 2, 3), 3, 2).Apply(score).Success);
        EditTestHelper.AssertSavedAs(score, new RemoveTupletCommand(At(0, 3)), Song(song));
    }

    [Fact]
    public void Join_OfTwoNotesOfOneTriplet_MakesAQuarterInTheTriplet()
    {
        const string song = "0.6.8{tu 3} 2.6.8{tu 3} 3.6.8{tu 3} 0.6.2 0.6.4 |";

        AssertProven(Song(song), () => new JoinCommand(At(0, 1)), "0.6.4{tu 3} 3.6.8{tu 3} 0.6.2 0.6.4 |");
    }
}
