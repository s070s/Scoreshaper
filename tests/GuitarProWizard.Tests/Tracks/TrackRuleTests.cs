using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Tests.Tracks;

[Collection(AlphaTabCollection.Name)]
public class TrackRuleTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("All")]
    [InlineData("all")]
    public void EmptyOrAllMatchesEveryTrack(string? text)
    {
        var rule = TrackRule.Parse(text);
        var score = TrackSongs.GuitarBassDrums();

        Assert.True(rule.IsAll);
        Assert.Equal([0, 1, 2], rule.Select(score));
    }

    [Theory]
    [InlineData("Guitars")]
    [InlineData("bass")]
    [InlineData("#1")]
    [InlineData("#2-4")]
    [InlineData("\"Lead\"")]
    [InlineData("Guitars, \"Keys, 2\", #5")]
    public void ValidRulesParse(string text)
    {
        bool parsed = TrackRule.TryParse(text, out _, out string error);

        Assert.True(parsed, error);
        Assert.Equal("", error);
    }

    [Theory]
    [InlineData("Guitarz")]
    [InlineData("#0")]
    [InlineData("#4-2")]
    [InlineData("#a")]
    [InlineData("#")]
    [InlineData("\"Lead")]
    [InlineData("\"\"")]
    [InlineData("\"Lead\" x")]
    [InlineData("Guitars,,Bass")]
    [InlineData("Guitars,")]
    public void InvalidRulesGiveClearError(string text)
    {
        bool parsed = TrackRule.TryParse(text, out _, out string error);

        Assert.False(parsed);
        Assert.False(string.IsNullOrWhiteSpace(error));
        Assert.Throws<FormatException>(() => TrackRule.Parse(text));
    }

    [Theory]
    [InlineData("Bass", new[] { 1 })]
    [InlineData("Drums", new[] { 2 })]
    [InlineData("#2-3", new[] { 1, 2 })]
    [InlineData("#3", new[] { 2 })]
    [InlineData("\"gUiT\"", new[] { 0 })]
    [InlineData("Drums, #1", new[] { 0, 2 })]
    [InlineData("Keys", new int[0])]
    public void SelectsMatchingTracks(string text, int[] expected)
    {
        var score = TrackSongs.GuitarBassDrums();

        Assert.Equal(expected, TrackRule.Parse(text).Select(score));
    }
}
