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

    [Fact]
    public void VoicesThatCloseDifferentAmounts_AreNamedInTheMessage_AndOneUndoTakesItBack()
    {
        string song = Song("1.6 r.4 3.6 4.6 | 1.6 2.6 3.6 4.6 | \\voice 5.5.2 r.2 | 5.5.1 |");
        var score = TestSongs.FromAlphaTex(song);
        var command = new CloseGapsCommand([new SelectedItem(Beat(0, 1), null), new SelectedItem(new BeatPosition(0, 0, 0, 1, 1), null)]);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("moved 1 beat earlier", result.Message);
        Assert.Contains("moved 2 beats earlier", result.Message);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), command);
    }

    [Fact]
    public void VoicesThatCloseTheSameAmount_SayNothingExtra()
    {
        var result = Close(0, 1).Apply(TestSongs.FromAlphaTex(Song("1.6 r 3.6 4.6 |")));

        Assert.Equal("", result.Message);
    }

    [Theory]
    [InlineData("1.6{ss} r 3.6 r |", 1)]
    [InlineData("1.6{h} r 3.6 r |", 1)]
    [InlineData("1.6{ss} r 3.6 r | 5.6{h} r 7.6 r |", 2)]
    public void CloseGaps_KeepsASlideOrHammerOnOverARest(string bars, int marks)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 " + bars);
        var places = score.Tracks[0].Staves[0].Bars.SelectMany((bar, index) => bar.Voices[0].Beats.Select((beat, at) => new SelectedItem(new BeatPosition(0, 0, index, 0, at), null)));

        var result = new CloseGapsCommand([.. places]).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain("Dropped", result.Message, StringComparison.Ordinal);
        Assert.Equal(marks, ScoreFacts.AllNotes(score).Count(note => note.IsHammerPullOrigin || note.SlideOutType == AlphaTab.Model.SlideOutType.Shift));
    }
}
