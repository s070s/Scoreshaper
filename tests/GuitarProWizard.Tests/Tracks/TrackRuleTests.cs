using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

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

    private static Score TwoTracks(string first, string second) =>
        TrackSongs.Build($"\\track \"{first}\" :4 0.6 r r r |", $"\\track \"{second}\" :4 0.6 r r r |");

    [Theory]
    // Names as 2.10.0 read them: from old Guitar Pro files, from MIDI files in a Windows alphabet and in UTF-8.
    [InlineData("\"Caf\uFFFD\"", "Cafe", "Café")]
    [InlineData("\"Caf?\"", "Cafe", "Café")]
    [InlineData("\"Caf??\"", "Cafe", "Café")]
    [InlineData("\"\uFFFD\uFFFD\uFFFD\uFFFD\uFFFD\uFFFD\"", "Μπάσο", "Κιθάρα")]
    [InlineData("\"????????????\"", "Μπάσο", "Κιθάρα")]
    // A no-break space is a space.
    [InlineData("\"Lead Gtr\"", "LeadGtr", "Lead\u00A0Gtr")]
    public void AQuotedNameSavedByAnOlderVersion_StillPicksItsTrack(string rule, string other, string picked)
    {
        var score = TwoTracks(other, picked);

        Assert.Equal([1], TrackRule.Parse(rule).Select(score));
    }

    [Fact]
    public void AQuotedBrokenSign_StillPicksATrackSavedWithIt()
    {
        var score = TestSongs.RoundTrip(TwoTracks("Guitar", "Caf\uFFFD"));

        Assert.Equal([1], TrackRule.Parse("\"Caf\uFFFD\"").Select(score));
    }

    [Fact]
    public void NamesThatDifferOnlyInTheirSpaces_AreTickedByNumber()
    {
        Assert.Equal("#1", TrackRuleBuilder.FromTicked([true, false], ["Lead\u00A0Gtr", "Lead Gtr"]));
    }

    [Fact]
    public void ABendLimitSavedForABrokenName_IsStillTheTracksLimit()
    {
        var editor = new EditorSettings();
        editor.RollBendLimits.Add(new TrackBendLimitEntry { TrackName = "Caf\uFFFD", UpSemitones = 4, DownSemitones = 3 });

        Assert.Equal(new RollCurveLimit(4, 3), RollBendLimits.For(editor, "Café"));
        Assert.Equal(RollCurveLimit.Guitar, RollBendLimits.For(editor, "Cafés"));
    }

    [Theory]
    [InlineData("\"Lead\" \"Bass\"")]
    [InlineData("\"Lead\"\"Bass\"")]
    public void TwoNamesWithoutAComma_AreRefusedWithASentenceThatSaysSo(string text)
    {
        Assert.False(TrackRule.TryParse(text, out _, out string error));

        Assert.Equal("Put a comma between two names, like \"Lead\", \"Bass\".", error);
    }

    [Theory]
    [InlineData("\"Phil Rudd | Gretsch \"Phonics\" Custom Kit | Drums\"")]
    [InlineData("\"SG Special \"Monkey\"\"")]
    public void AQuotedWordInsideAName_StaysAllowed(string text)
    {
        Assert.True(TrackRule.TryParse(text, out _, out string error), error);
    }
}
