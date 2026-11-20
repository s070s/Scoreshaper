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
    [InlineData("guitar")]
    [InlineData("GUITAR")]
    [InlineData("Basses")]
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
    [InlineData("guitar", new[] { 0 })]
    [InlineData("Guitars", new[] { 0 })]
    [InlineData("basses", new[] { 1 })]
    [InlineData("Bass", new[] { 1 })]
    [InlineData("drum", new[] { 2 })]
    public void FamilyWordsWorkInSingularAndPluralInAnyCase(string text, int[] expected)
    {
        var score = TrackSongs.GuitarBassDrums();

        Assert.Equal(expected, TrackRule.Parse(text).Select(score));
    }

    [Fact]
    public void SoundRemarkNamesAGuitarSoundOnABassName()
    {
        var score = TrackSongs.Build("\\track \"Bass Guitar\" \\instrument 25 :4 0.6 r r r |", TrackSongs.BassTrack + " :4 0.4 r r r |");

        Assert.Equal("guitar sound", InstrumentFamilies.SoundRemark(score.Tracks[0]));
        Assert.Equal("", InstrumentFamilies.SoundRemark(score.Tracks[1]));
    }

    [Theory]
    [InlineData("Bassoon", 70)]
    [InlineData("Bass Trombone", 57)]
    [InlineData("Contrabassoon", 70)]
    public void SoundRemarkIgnoresWindNamesThatContainBass(string name, int program)
    {
        var score = TrackSongs.Build("\\track \"Guitar\" :4 0.6 r r r |");
        score.Tracks[0].Name = name;
        score.Tracks[0].PlaybackInfo.Program = (uint)program;

        Assert.Equal("", InstrumentFamilies.SoundRemark(score.Tracks[0]));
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
