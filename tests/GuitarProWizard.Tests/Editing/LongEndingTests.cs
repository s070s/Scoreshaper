using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>An ending of several bars has its mark on the first bar only: Delete bars and Join bars read it so.</summary>
public class LongEndingTests
{
    /// <summary>Bars of one note each, the fret naming the bar; a repeat from the first bar, the given endings and repeat ends.</summary>
    private static Score Repeat(int bars, int[] marks, int[] ends)
    {
        var score = TestSongs.FromAlphaTex(Song(string.Join(" ", Enumerable.Range(0, bars).Select(bar => $"{bar}.6.1 |"))));
        score.MasterBars[0].IsRepeatStart = true;
        for (int ending = 0; ending < marks.Length; ending++)
        {
            score.MasterBars[marks[ending]].AlternateEndings = 1 << ending;
        }

        foreach (int end in ends)
        {
            score.MasterBars[end].RepeatCount = 2;
        }

        score.RebuildRepeatGroups();
        return score;
    }

    private static string Signs(Score score) => string.Join(" ", score.MasterBars.Select(masterBar => $"{(int)masterBar.AlternateEndings}:{(int)masterBar.RepeatCount}"));

    [Theory]
    // A first ending of two and of three bars.
    [InlineData(5, new[] { 1, 3 }, new[] { 2 }, 1, "0:0 1:2 2:0 0:0")]
    [InlineData(6, new[] { 1, 4 }, new[] { 3 }, 1, "0:0 1:0 0:2 2:0 0:0")]
    // A second ending of two bars with a repeat end of its own.
    [InlineData(6, new[] { 1, 2, 4 }, new[] { 1, 3 }, 2, "0:0 1:2 2:2 4:0 0:0")]
    public void DeletingTheFirstBarOfALongerEnding_MovesItsMarkToTheNextBar(int bars, int[] marks, int[] ends, int deleted, string expected)
    {
        var score = Repeat(bars, marks, ends);
        var command = new DeleteBarsCommand(deleted, deleted);
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Signs(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void DeletingAWholeOneBarEnding_MovesNoMark()
    {
        var score = Repeat(4, [1, 2], [1]);

        Assert.True(new DeleteBarsCommand(2, 2).Apply(score).Success);

        Assert.Equal([0, 1, 0], score.MasterBars.Select(masterBar => (int)masterBar.AlternateEndings));
    }

    [Fact]
    public void TheTwoBarsOfAnEnding_Join_AndKeepTheMarkAndTheRepeatEnd()
    {
        var score = Repeat(4, [1, 3], [2]);
        var command = new JoinBarsCommand(1, 2);
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("0:0 1:2 2:0", Signs(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void JoiningOverTheStartOfAnEnding_IsRefused()
    {
        var score = Repeat(4, [1, 3], [2]);

        var result = new JoinBarsCommand(0, 1).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("other endings", result.Message, StringComparison.Ordinal);
    }
}
