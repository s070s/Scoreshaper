using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Tests.Tracks;

/// <summary>The tick boxes of the Tracks page and the typed Keep tracks rule must always mean the same tracks.</summary>
[Collection(AlphaTabCollection.Name)]
public class TrackRuleBuilderTests
{
    [Theory]
    [InlineData(new[] { true, false, true }, "#1, #3")]
    [InlineData(new[] { false, true, true, true }, "#2-4")]
    [InlineData(new[] { true, true, false, true, true }, "#1-2, #4-5")]
    [InlineData(new[] { true, true, true }, "All")]
    [InlineData(new[] { false, false }, "")]
    public void FromTicked_WritesTrackNumbersWithRuns(bool[] ticked, string expected) =>
        Assert.Equal(expected, TrackRuleBuilder.FromTicked(ticked));

    [Fact]
    public void RuleFromTickedTracks_SelectsTheSameTracksAsTheTypedRule()
    {
        var score = TrackSongs.GuitarBassDrums();

        string fromBoxes = TrackRuleBuilder.FromTicked([true, false, true]);

        Assert.Equal(TrackRule.Parse("#1, #3").Select(score), TrackRule.Parse(fromBoxes).Select(score));
        Assert.Equal([0, 2], TrackRule.Parse(fromBoxes).Select(score));
    }

    [Theory]
    [InlineData("Guitars", new[] { true, false, false })]
    [InlineData("Bass, Drums", new[] { false, true, true })]
    [InlineData("#2-3", new[] { false, true, true })]
    [InlineData("\"drum\"", new[] { false, false, true })]
    [InlineData("All", new[] { true, true, true })]
    [InlineData("", new[] { true, true, true })]
    public void TypedRule_TicksTheTracksItTakes(string typed, bool[] expected)
    {
        var score = TrackSongs.GuitarBassDrums();

        var ticked = TrackRuleBuilder.TickedBy(typed, score);

        Assert.Equal(expected, ticked);
    }

    [Theory]
    [InlineData("Guitars")]
    [InlineData("Bass, Drums")]
    [InlineData("#1, #3")]
    [InlineData("\"drum\"")]
    public void TypedRule_ThenBoxes_GiveTheSameTracksAgain(string typed)
    {
        var score = TrackSongs.GuitarBassDrums();

        var ticked = TrackRuleBuilder.TickedBy(typed, score)!;
        string rebuilt = TrackRuleBuilder.FromTicked(ticked);

        Assert.Equal(TrackRule.Parse(typed).Select(score), TrackRule.Parse(rebuilt).Select(score));
    }

    [Fact]
    public void EveryCombinationOfBoxes_GivesARuleForExactlyThoseTracks()
    {
        var score = TrackSongs.GuitarBassDrums();

        for (int mask = 1; mask < 8; mask++)
        {
            bool[] ticked = [(mask & 1) != 0, (mask & 2) != 0, (mask & 4) != 0];
            var expected = Enumerable.Range(0, 3).Where(index => ticked[index]).ToList();

            Assert.Equal(expected, TrackRule.Parse(TrackRuleBuilder.FromTicked(ticked)).Select(score));
        }
    }

    [Fact]
    public void TypedRuleThatIsNotValid_LeavesTheBoxesAlone() =>
        Assert.Null(TrackRuleBuilder.TickedBy("Guitars,", TrackSongs.GuitarBassDrums()));
}
