using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

[Collection(AlphaTabCollection.Name)]
public sealed class EndingWindowStateTests
{
    private const string SixBars = "\\title \"T\" . :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 | 3.6 3.6 3.6 3.6 | 4.6 4.6 4.6 4.6 |";

    /// <summary>The song as it comes from a Guitar Pro file, after these changes.</summary>
    private static EditorScreen Open(params IEditCommand[] commands)
    {
        var score = TestSongs.FromAlphaTex(SixBars);
        foreach (var command in commands)
        {
            var result = command.Apply(score);
            Assert.True(result.Success, result.Message);
        }

        var opened = ScoreReader.Load(GuitarProWriter.ToBytes(score));
        return new EditorScreen(new EditorSong(opened, "", SongPlace.New, [], []));
    }

    private static EditorScreen OpenWithTwoEndings() =>
        Open(RepeatCommand.End(1, 2), RepeatCommand.Start(0, true), new EndingCommand(1, 1, 1), new EndingCommand(2, 2, 2));

    [Theory]
    [InlineData(1, 1, 1, "Ending of bar 2")]
    [InlineData(2, 2, 2, "Ending of bar 3")]
    [InlineData(1, 2, 1, "Ending of bars 2 to 3")]
    public void TicksOfTheSongAreFilledIn_AndOkWithoutAChangeLeavesTheSongAsItIs(int first, int last, int ticks, string heading)
    {
        using var screen = OpenWithTwoEndings();
        var before = EditTestHelper.SavedContent(screen.Score);
        var state = new EndingWindowState(screen, first, last);

        var result = state.Apply(state.Ticks);

        Assert.Equal((ticks, heading), (state.Ticks, state.Heading));
        Assert.Equal("The ending was not changed.", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void OnTheBarAfterARepeatEndWithoutEndings_TheSecondIsTicked_AndOkWritesItInOneStep()
    {
        using var screen = Open(RepeatCommand.End(1, 2), RepeatCommand.Start(0, true));
        var before = EditTestHelper.SavedContent(screen.Score);
        var state = new EndingWindowState(screen, 2, 2);

        var result = state.Apply(state.Ticks);

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, state.Ticks);
        Assert.Equal(2, (int)screen.Score.MasterBars[2].AlternateEndings);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void OnTheBarAfterTwoEndingsWithTheirOwnSigns_TheThirdIsTicked()
    {
        using var screen = Open(RepeatCommand.End(1, 2), RepeatCommand.Start(0, true), new EndingCommand(1, 1, 1), new EndingCommand(2, 2, 2), RepeatCommand.End(2, 2));

        var state = new EndingWindowState(screen, 3, 3);

        Assert.Equal(4, state.Ticks);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void ABarWithoutAnEndingThatFollowsNoRepeatEnd_HasNoTick(int bar)
    {
        using var screen = Open(RepeatCommand.End(1, 2), RepeatCommand.Start(0, true));

        var state = new EndingWindowState(screen, bar, bar);

        Assert.Equal(0, state.Ticks);
        Assert.False(state.Apply(0).Success);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void NoTickTakesTheEndingOff_AndTheRepeatStays()
    {
        using var screen = OpenWithTwoEndings();

        var result = new EndingWindowState(screen, 2, 2).Apply(0);

        Assert.True(result.Success, result.Message);
        Assert.Equal(0, (int)screen.Score.MasterBars[2].AlternateEndings);
        Assert.Equal(2, (int)screen.Score.MasterBars[1].RepeatCount);
        Assert.True(screen.Score.MasterBars[0].IsRepeatStart);
    }

    [Fact]
    public void TheApp_ShowsTheWindow_AndThePlaysBox()
    {
        Assert.Contains("askEnding: Dialogs.AskEnding", AppSource.File("ViewModels", "EditorViewModel.cs"), StringComparison.Ordinal);
        Assert.Contains("new EndingWindow(state)", AppSource.File("Dialogs.cs"), StringComparison.Ordinal);
        Assert.Contains("Field(PanelField.RepeatPlays, \"Plays\")", AppSource.File("ViewModels", "EditorSidePanelViewModel.cs"), StringComparison.Ordinal);
    }
}
