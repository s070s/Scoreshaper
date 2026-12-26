using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Tests.Tracks;

/// <summary>The tick boxes of the Tracks page and the typed Keep tracks rule must always mean the same tracks.</summary>
[Collection(AlphaTabCollection.Name)]
public class TrackRuleBuilderTests
{
    private static readonly string[] Names = ["Guitar", "Bass", "Drums"];

    [Theory]
    [InlineData(new[] { true, false, true }, "\"Guitar\", \"Drums\"")]
    [InlineData(new[] { false, true, false }, "\"Bass\"")]
    [InlineData(new[] { true, true, true }, "All")]
    public void FromTicked_WritesTheNamesInQuotes(bool[] ticked, string expected) =>
        Assert.Equal(expected, TrackRuleBuilder.FromTicked(ticked, Names));

    [Fact]
    public void FromTicked_NoTickedTrack_IsNullNotEmpty() =>
        Assert.Null(TrackRuleBuilder.FromTicked([false, false, false], Names));

    [Theory]
    [InlineData(new[] { true, false, true, false, true }, new[] { "A", "B", "", "D", "E" }, "#1, #3, #5")]
    [InlineData(new[] { false, true, true, true }, new[] { "A", "B, b", "C", "D" }, "#2-4")]
    [InlineData(new[] { true, true, false, true, true }, new[] { "A", "B \"x\"", "C", "D", "E" }, "#1-2, #4-5")]
    public void FromTicked_FallsBackToNumbers_WhenANameCannotBeWrittenInQuotes(bool[] ticked, string[] names, string expected) =>
        Assert.Equal(expected, TrackRuleBuilder.FromTicked(ticked, names));

    [Fact]
    public void FromTicked_FallsBackToNumbers_WhenAQuotedNameWouldAlsoPickAnotherTrack() =>
        Assert.Equal("#1", TrackRuleBuilder.FromTicked([true, false, false], ["Guitar", "Rhythm Guitar", "Bass"]));

    [Fact]
    public void FromTicked_DuplicateNames_AreWrittenOnce() =>
        Assert.Equal("\"Guitar\"", TrackRuleBuilder.FromTicked([true, true, false], ["Guitar", "guitar", "Bass"]));

    [Fact]
    public void FromTicked_TwoTracksWithTheSameNameWhereOnlyOneIsTicked_FallsBackToNumbers() =>
        Assert.Equal("#2", TrackRuleBuilder.FromTicked([false, true, false], ["Guitar", "Guitar", "Bass"]));

    [Fact]
    public void RuleFromTickedTracks_SelectsTheSameTracksAsTheTypedRule()
    {
        var score = TrackSongs.GuitarBassDrums();

        string fromBoxes = TrackRuleBuilder.FromTicked([true, false, true], Names)!;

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
        string rebuilt = TrackRuleBuilder.FromTicked(ticked, TrackNames(score))!;

        Assert.Equal(TrackRule.Parse(typed).Select(score), TrackRule.Parse(rebuilt).Select(score));
    }

    private static string[] TrackNames(Score score) => score.Tracks.Select(track => track.Name ?? "").ToArray();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryCombinationOfBoxes_GivesARuleForExactlyThoseTracks(bool twoGuitars)
    {
        var score = twoGuitars ? TrackSongs.TwoGuitars() : TrackSongs.GuitarBassDrums();
        int count = score.Tracks.Count;

        for (int mask = 1; mask < (1 << count); mask++)
        {
            bool[] ticked = Enumerable.Range(0, count).Select(index => (mask & (1 << index)) != 0).ToArray();
            var expected = Enumerable.Range(0, count).Where(index => ticked[index]).ToList();

            Assert.Equal(expected, TrackRule.Parse(TrackRuleBuilder.FromTicked(ticked, TrackNames(score))!).Select(score));
        }
    }

    /// <summary>Guitar 1 to Guitar 14, then "Guitar 1 (left)".</summary>
    private static Score ManyNumberedGuitars() => TrackSongs.Build(
        [.. Enumerable.Range(1, 14).Select(number => $"Guitar {number}").Append("Guitar 1 (left)").Select(name => $"\\track \"{name}\" :4 0.6 r r r |")]);

    [Fact]
    public void RuleFromTickingGuitar1_TakesNoGuitar10To14InAnotherSong()
    {
        string rule = TrackRuleBuilder.FromTicked([true, false, false], ["Guitar 1", "Guitar 2", "Bass"])!;

        Assert.Equal("\"Guitar 1\"", rule);
        Assert.Equal([0, 14], TrackRule.Parse(rule).Select(ManyNumberedGuitars()));
    }

    [Fact]
    public void FromTicked_Guitar1BesideGuitar10_IsWrittenAsItsName() =>
        Assert.Equal("\"Guitar 1\"", TrackRuleBuilder.FromTicked([true, false], ["Guitar 1", "Guitar 10"]));

    [Theory]
    [InlineData("\"2 String\"", "12 String", false)]
    [InlineData("\"2 String\"", "Bass 2 String", true)]
    [InlineData("\"Guitar 1\"", "Guitar 12 and Guitar 1", true)]
    [InlineData("\"Lead\"", "Lead Guitar", true)]
    [InlineData("\"Bass\"", "Bass Guitar", true)]
    public void QuotedName_NeverCutsANumberInTwo(string rule, string trackName, bool isTaken)
    {
        var score = TrackSongs.Build($"\\track \"{trackName}\" :4 0.6 r r r |");

        Assert.Equal(isTaken, TrackRule.Parse(rule).Matches(score.Tracks[0]));
    }

    [Fact]
    public void TypedRuleThatIsNotValid_LeavesTheBoxesAlone() =>
        Assert.Null(TrackRuleBuilder.TickedBy("Guitars,", TrackSongs.GuitarBassDrums()));
}
