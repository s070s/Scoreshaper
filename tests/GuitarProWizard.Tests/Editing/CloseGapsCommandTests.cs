using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class CloseGapsCommandTests
{
    private static CloseGapsCommand Close(int bar, params int[] beats) => new([.. beats.Select(beat => new SelectedItem(Beat(bar, beat), null))]);

    [Fact]
    public void TheRestsInTheSelectionGo_TheMusicAfterThemMovesEarlier_AndTheSpaceAtTheEndBecomesARest()
    {
        AssertProven(Song("1.6 r 3.6 4.6 |"), () => Close(0, 0, 1, 2), "1.6 3.6 4.6 r |");
        AssertProven(Song("1.6 r 3.6 4.6 |"), () => Close(0, 1), "1.6 3.6 4.6 r |");
    }

    [Fact]
    public void TheMusicOfTheNextBarsMovesEarlierToo_OnTheSameBarLines()
    {
        AssertProven(Song("1.6 r 3.6 4.6 | 5.6 6.6 7.6 8.6 |"), () => Close(0, 0, 1, 2, 3), "1.6 3.6 4.6 5.6 | 6.6 7.6 8.6 r |");
    }

    [Fact]
    public void ARestAfterTheLastSelectedBeatStays_ARestOnlyBeforeItGoes()
    {
        AssertProven(Song("1.6 r 3.6 r |"), () => Close(0, 0, 1, 2), "1.6 3.6 r r |");
        AssertRefused(Song("1.6 r 3.6 r |"), Close(0, 0), "The selection has no rests to close.");
    }

    [Fact]
    public void ANoteThatMovesAcrossABarLineIsCutIntoTiedPieces()
    {
        // The whole note of bar 2 starts a quarter before the end of bar 1: a quarter there, a dotted half tied to it in bar 2.
        var score = TestSongs.FromAlphaTex(Song("1.6 r 3.6.2 | 5.6.1 |"));

        Assert.True(Close(0, 0, 1, 2).Apply(score).Success);

        var bars = score.Tracks[0].Staves[0].Bars;
        Assert.Equal([4, 2, 4], bars[0].Voices[0].Beats.Select(beat => (int)beat.Duration));
        Assert.Equal([2, 4], bars[1].Voices[0].Beats.Select(beat => (int)beat.Duration));
        Assert.Equal(1, (int)bars[1].Voices[0].Beats[0].Dots);
        Assert.True(bars[1].Voices[0].Beats[0].Notes[0].IsTieDestination);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Song("1.6 r 3.6.2 | 5.6.1 |")), Close(0, 0, 1, 2));
    }

    [Fact]
    public void RefusesAnEmptySelection()
    {
        AssertRefused(Song("1.6 r 3.6 4.6 |"), Close(0), "Select notes or rests first.");
    }
}
