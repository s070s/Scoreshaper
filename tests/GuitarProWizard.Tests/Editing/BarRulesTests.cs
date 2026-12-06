using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class BarRulesTests
{
    private const string TwoBars = "\\title \"T\" . :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |";

    private static TestEditCommand SetFret(int bar, int fret) =>
        new(0, bar, 0, beat => beat.Notes[0].Fret = fret, $"Set fret {fret}");

    [Fact]
    public void FretChange_IsSavedReopenedAndUndoneToTheSameBytes()
    {
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(TwoBars), SetFret(0, 7), "\\title \"T\" . :4 7.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 |");
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(TwoBars), SetFret(1, 3));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(TwoBars), SetFret(0, 7));
    }

    [Fact]
    public void LongerNote_IsRefusedAndLeavesTheSongByteIdentical()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var before = EditTestHelper.SavedContent(score);
        var longer = new TestEditCommand(0, 1, 0, beat => beat.Duration = Duration.Half, "Make the note longer");

        var result = longer.Apply(score);

        Assert.False(result.Success);
        Assert.Equal("Bar 2 is full: shorten a note first.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void FretAboveTheLimit_IsRefusedWithAPlainSentence()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var before = EditTestHelper.SavedContent(score);

        var result = SetFret(0, 30).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("Bar 1: fret 30 cannot be played; frets go from 0 to 24.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void FretLimit_ShrinksWithTheCapo()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\capo 2 :4 0.6 2.6 3.6 0.6 |");

        Assert.Equal("", SetFret(0, 22).Apply(score).Message);
        Assert.Equal("Bar 1: fret 23 cannot be played; frets go from 0 to 22.", SetFret(0, 23).Apply(score).Message);
    }

    [Fact]
    public void Result_NamesTheChangedBars()
    {
        var result = SetFret(1, 3).Apply(TestSongs.FromAlphaTex(TwoBars));

        Assert.Equal([1], result.ChangedBars);
    }

    [Fact]
    public void OpenedSongWithAShortBar_IsReportedAndNotChanged()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 2.6 3.6 | 5.6 5.6 5.6 5.6 |");
        var before = EditTestHelper.SavedContent(score);

        var problems = BarRules.FindLengthProblems(score);

        var problem = Assert.Single(problems);
        Assert.Equal((0, 0, 0), (problem.TrackIndex, problem.BarIndex, problem.VoiceIndex));
        Assert.Equal((2880.0, 3840.0), (problem.ActualTicks, problem.ExpectedTicks));
        Assert.False(problem.IsTooLong);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void CorrectSong_HasNoLengthProblems()
    {
        Assert.Empty(BarRules.FindLengthProblems(TestSongs.FromAlphaTex(TwoBars)));
    }
}
