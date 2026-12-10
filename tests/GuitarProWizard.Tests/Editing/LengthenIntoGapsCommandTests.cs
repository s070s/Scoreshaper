using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class LengthenIntoGapsCommandTests
{
    private static LengthenIntoGapsCommand Lengthen(int bar, params int[] beats) => new([.. beats.Select(beat => new SelectedItem(Beat(bar, beat), null))]);

    [Fact]
    public void ANoteTakesTheRestsAfterIt_ItsStartStaysAndTheBarTotalIsRight()
    {
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(Song("1.6 r 3.6 4.6 |")), Lengthen(0, 0), Song("1.6.2 3.6.4 4.6.4 |"));
        AssertProven(Song("1.6 r r r |"), () => Lengthen(0, 0), "1.6.1 |");
        AssertProven(Song("1.6 r 3.6 r |"), () => Lengthen(0, 0, 2), "1.6.2 3.6.2 |");
    }

    [Fact]
    public void ARestAfterANoteThatIsNotSelectedStays_AndSoDoesARestBeforeASelectedNote()
    {
        AssertProven(Song("1.6 r 3.6 r |"), () => Lengthen(0, 2), "1.6 r 3.6.2 |");
        AssertProven(Song("r 2.6 r 4.6 |"), () => Lengthen(0, 1), "r 2.6.2 4.6.4 |");
    }

    [Fact]
    public void ALengthThatIsNotOneNoteValueIsWrittenAsTiedPieces()
    {
        // A quarter and three eighth rests are 2400 ticks: a half note tied to an eighth.
        var score = TestSongs.FromAlphaTex(Song("1.6.4 r.8 r.8 r.8 3.6.4 4.6.8 |"));

        Assert.True(Lengthen(0, 0).Apply(score).Success);

        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal([2, 8, 4, 8], beats.Select(beat => (int)beat.Duration));
        Assert.True(beats[1].Notes[0].IsTieDestination);
        Assert.Equal(beats[0].Notes[0].RealValue, beats[1].Notes[0].RealValue);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Song("1.6.4 r.8 r.8 r.8 3.6.4 4.6.8 |")), Lengthen(0, 0));
    }

    [Fact]
    public void TheRestsOfTheNextBarsAreTakenToo_CutAtTheBarLineIntoTiedPieces()
    {
        AssertProven(Song("1.6 2.6 3.6 4.6 | r.1 | 5.6.1 |"), () => Lengthen(0, 3), "1.6 2.6 3.6 4.6 | -.6.1 | 5.6.1 |");
    }

    [Fact]
    public void RefusesWhenNoSelectedNoteHasARestAfterIt()
    {
        AssertRefused(Song("1.6 2.6 3.6 4.6 |"), Lengthen(0, 0, 1), "No selected note has a rest after it to fill.");
        AssertRefused(Song("1.6 r 3.6 4.6 |"), Lengthen(0), "Select notes or rests first.");
    }

    [Fact]
    public void RefusesATupletInTheChangedRange()
    {
        AssertRefused(Song("1.6.8 {tu 3} 2.6.8 {tu 3} 3.6.8 {tu 3} r.4 r.2 |"), Lengthen(0, 0), "A tuplet in bar 1 cannot be lengthened, so nothing was changed: leave it out of the selection, or make its notes plain first.");
    }
}
