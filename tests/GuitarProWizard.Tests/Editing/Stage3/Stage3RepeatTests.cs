using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Validation;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3 repeats: nested repeats and several repeat ends on one start are kept by a Guitar Pro save and play in order, crossed repeats are refused, the
/// count text is drawn. Custom ending text and line style (REP-006), winged signs (REP-002) and jump and marker text (REP-009) are lost by a Guitar Pro
/// save, so they are not built.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3RepeatTests
{
    private static Score Song(int bars) =>
        TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" " + string.Concat(Enumerable.Repeat(":4 5.6 6.6 7.6 8.6 | ", bars)));

    private static void Run(Score score, params IEditCommand[] commands) =>
        commands.ToList().ForEach(command => Assert.True(command.Apply(score).Success));

    /// <summary>The bars in the order the player plays them, as numbers from 1.</summary>
    private static string PlayOrder(Score score)
    {
        MidiWriter.ToBytes(score, out var played);
        return string.Join(" ", played.Select(bar => bar.Bar.Index + 1));
    }

    [Fact]
    public void NestedRepeats_AreKept_BySave_AndPlayInnerThenOuter()
    {
        var score = Song(6);
        Run(score, RepeatCommand.End(2, 2), RepeatCommand.End(3, 3), RepeatCommand.Start(0, true), RepeatCommand.Start(1, true));

        var reopened = TestSongs.RoundTrip(score);

        Assert.Equal("", OutputValidator.CheckRepeats(reopened));
        Assert.Equal([true, true, false, false], reopened.MasterBars.Take(4).Select(masterBar => masterBar.IsRepeatStart));
        Assert.Equal([0.0, 0.0, 2.0, 3.0], reopened.MasterBars.Take(4).Select(masterBar => masterBar.RepeatCount));
        Assert.Equal("1 2 3 2 3 4 1 2 3 2 3 4 1 2 3 2 3 4 5 6", PlayOrder(reopened));
    }

    [Fact]
    public void SeveralRepeatEndsOnOneStart_AreKept_BySave_AndPlayInOrder()
    {
        var score = Song(5);
        Run(score, RepeatCommand.End(1, 2), RepeatCommand.End(3, 2), RepeatCommand.Start(0, true));

        var reopened = TestSongs.RoundTrip(score);

        Assert.Equal("", OutputValidator.CheckRepeats(reopened));
        Assert.Equal("1 2 1 2 3 4 1 2 1 2 3 4 5", PlayOrder(reopened));
    }

    [Fact]
    public void ARepeatStartInsideAnEnding_IsRefusedAsCrossed_AndNothingChanges()
    {
        var score = Song(5);
        Run(score, RepeatCommand.End(1, 2), RepeatCommand.End(4, 2), RepeatCommand.Start(0, true), new EndingCommand(1, 1, 1), new EndingCommand(2, 3, 2));
        var before = EditTestHelper.SavedContent(score);

        var result = RepeatCommand.Start(3, true).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("The repeat that starts at bar 4 begins inside the ending at bar 2, so the repeats cross. Move the repeat start out of the ending.", result.Message);
        Assert.False(score.MasterBars[3].IsRepeatStart);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void NestedRepeats_UndoAndRedoWork()
    {
        var score = Song(6);
        Run(score, RepeatCommand.End(2, 2), RepeatCommand.End(3, 3), RepeatCommand.Start(0, true));
        EditTestHelper.AssertUndoRestoresBytes(score, RepeatCommand.Start(1, true));
    }

    [Fact]
    public void ARepeatCountOfThree_IsDrawnAsX3_AboveTheEndSign()
    {
        var score = Song(3);
        Run(score, RepeatCommand.End(1, 3), RepeatCommand.Start(0, true));

        Assert.Contains("x3", Stage3Drawing.Texts(score));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASongWithTwoFaultyEndings_CanBeMendedOneAfterTheOther(bool hasRepeatEnd)
    {
        var score = Song(8);
        if (hasRepeatEnd)
        {
            score.MasterBars[5].RepeatCount = 2;
            score.MasterBars[0].IsRepeatStart = true;
        }

        score.MasterBars[3].AlternateEndings = 1;
        score.MasterBars[4].AlternateEndings = 4;
        BarLayout.Relink(score);

        Assert.True(new EndingCommand(3, 3, 0).Apply(score).Success);
        Assert.True(new EndingCommand(4, 4, 0).Apply(score).Success);
    }
}
