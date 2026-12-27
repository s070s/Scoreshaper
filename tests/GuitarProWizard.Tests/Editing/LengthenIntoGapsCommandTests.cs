using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class LengthenIntoGapsCommandTests
{
    [Fact]
    public void ADeadSlap_IsNoGap_SoTheNoteEndsInFrontOfIt()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6 r r r |");
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2].DeadSlapped = true;

        var result = Lengthen(0, 0).Apply(score);

        Assert.True(result.Success, result.Message);
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(Duration.Half, beats[0].Duration);
        Assert.True(beats[1].DeadSlapped);
    }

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

    private const string HeldToTheBar = "no note follows, so the note was held to the end of its bar only.";

    /// <summary>Every bar as its beats: the fret (r for a rest) and the written value; a tied note has a "-" in front.</summary>
    private static string Read(Score score) => string.Join(" | ", score.Tracks[0].Staves[0].Bars.Select(bar => string.Join(" ", bar.Voices[0].Beats.Select(beat =>
        beat.Notes.Count == 0 ? $"r{(int)beat.Duration}" : $"{(beat.Notes[0].IsTieDestination ? "-" : "")}{(int)beat.Notes[0].Fret}:{(int)beat.Duration}"))));

    /// <summary>A repeat sign must stand before anything else of its bar, so these songs give every length themselves.</summary>
    private static Score Signed(string bars) => TestSongs.FromAlphaTex("\\title \"T\" . " + bars);

    private static void AssertHeld(Score score, LengthenIntoGapsCommand command, string bars, string message)
    {
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(bars, Read(score));
        Assert.Equal(message, result.Message ?? "");
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void WithNoNoteLeft_TheNoteIsHeldToTheEndOfItsOwnBarOnly_AndTheBarIsNamed()
    {
        var score = TestSongs.FromAlphaTex(Song("1.6.4 r.4 r.2 | r.1 | r.1 | r.1 |"));

        AssertHeld(score, Lengthen(0, 0), "1:1 | r1 | r1 | r1", "Bar 1: " + HeldToTheBar);
    }

    [Fact]
    public void WithANoteInTheLastBar_TheNoteIsHeldToIt()
    {
        var score = TestSongs.FromAlphaTex(Song("1.6.4 r.4 r.2 | r.1 | 3.6.1 |"));

        AssertHeld(score, Lengthen(0, 0), "1:1 | -1:1 | 3:1", "");
    }

    [Theory]
    [InlineData("\\rc 2 1.6.4 r.4 r.2 | r.1 | 3.6.1 |", "held to the repeat sign only.")]
    [InlineData("1.6.4 r.4 r.2 | \\ro r.1 | \\rc 2 3.6.1 |", "held to the repeat sign only.")]
    [InlineData("\\ro 1.6.4 r.4 r.2 | \\ae 1 \\rc 2 r.1 | 3.6.1 |", "held to the ending bracket only.")]
    public void ARepeatOrAnEndingBeforeTheNextNote_StopsAtTheEndOfTheNotesBar(string bars, string why)
    {
        var score = Signed(bars);

        AssertHeld(score, Lengthen(0, 0), "1:1 | r1 | 3:1", "Bar 1: " + why);
    }

    [Fact]
    public void AJumpBeforeTheNextNote_StopsAtTheEndOfTheNotesBar()
    {
        var score = TestSongs.FromAlphaTex(Song("1.6.4 r.4 r.2 | r.1 | 3.6.1 |"));
        score.MasterBars[0].AddDirection(Direction.JumpDaCapo);

        AssertHeld(score, Lengthen(0, 0), "1:1 | r1 | 3:1", "Bar 1: held to the jump only.");
    }

    [Fact]
    public void ARepeatSignBetweenTwoSelectedNotes_StopsTheFirstOne_AndTheSecondIsHeldAsUsual()
    {
        var score = Signed("1.6.4 r.4 r.2 | \\rc 2 r.1 | 3.6.4 r.4 r.2 |");
        var command = new LengthenIntoGapsCommand([new SelectedItem(Beat(0, 0), null), new SelectedItem(Beat(2, 0), null)]);

        AssertHeld(score, command, "1:1 | r1 | 3:1", "Bar 1: held to the repeat sign only.");
    }

    [Fact]
    public void MoreThanThreeBars_AreNamedByTheFirstThreeAndACount()
    {
        const string Bar = "\\rc 2 1.6.4 r.4 r.2 | r.1 | ";
        var score = Signed(Bar + Bar + Bar + Bar);
        var command = new LengthenIntoGapsCommand([.. Enumerable.Range(0, 4).Select(note => new SelectedItem(Beat(2 * note, 0), null))]);

        AssertHeld(score, command, "1:1 | r1 | 1:1 | r1 | 1:1 | r1 | 1:1 | r1", "Bars 1, 3, 5 and 1 more: held to the repeat sign only.");
    }

    [Theory]
    [InlineData("1.6{ss} r 3.6 r |", 1)]
    [InlineData("1.6{h} r 3.6 r |", 1)]
    [InlineData("1.6{ss} r 3.6 r | 5.6{h} r 7.6 r |", 2)]
    public void LengthenIntoGaps_KeepsASlideOrHammerOnOverARest(string bars, int marks)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 " + bars);
        var places = score.Tracks[0].Staves[0].Bars.SelectMany((bar, index) => bar.Voices[0].Beats.Select((beat, at) => new SelectedItem(new BeatPosition(0, 0, index, 0, at), null)));

        var result = new LengthenIntoGapsCommand([.. places]).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain("Dropped", result.Message, StringComparison.Ordinal);
        Assert.Equal(marks, ScoreFacts.AllNotes(score).Count(note => note.IsHammerPullOrigin || note.SlideOutType == AlphaTab.Model.SlideOutType.Shift));
    }
}
