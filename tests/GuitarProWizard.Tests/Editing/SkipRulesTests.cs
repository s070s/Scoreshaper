using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class SkipRulesTests
{
    private static List<Beat> Beats(string alphaTex, int track = 0) =>
        [.. TestSongs.FromAlphaTex(alphaTex).Tracks[track].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)];

    [Fact]
    public void PitchReasonFor_FindsDrumsTiesHarmonicsAndOtherwiseNoPlace()
    {
        var guitar = Beats(":4 3.6 -.6 5.6{nh} 7.6 |");
        var drums = Beats("\\track \"Drums\" \\instrument percussion :4 36 42 38 42 |");

        Assert.Equal(SkipReason.Tied, SkipRules.PitchReasonFor(guitar[0]));
        Assert.Equal(SkipReason.Tied, SkipRules.PitchReasonFor(guitar[1]));
        Assert.Equal(SkipReason.Harmonic, SkipRules.PitchReasonFor(guitar[2]));
        Assert.Equal(SkipReason.NoPlayablePlace, SkipRules.PitchReasonFor(guitar[3]));
        Assert.Equal(SkipReason.Drum, SkipRules.PitchReasonFor(drums[0]));
    }

    [Fact]
    public void CutReasonFor_FindsTupletsAndTies_AndNullForAPlainBeat()
    {
        var beats = Beats(":8 3.6 {tu 3} 5.6 {tu 3} 7.6 {tu 3} :4 3.6 -.6 5.6 |");

        Assert.Equal(SkipReason.Tuplet, SkipRules.CutReasonFor(beats[0]));
        Assert.Equal(SkipReason.Tied, SkipRules.CutReasonFor(beats[3]));
        Assert.Null(SkipRules.CutReasonFor(beats[5]));
    }

    [Fact]
    public void Sentence_GivesOneSentenceAndFixPerReason_NamingAtMostFivePlaces()
    {
        var beats = Beats(":4 3.6 3.6 3.6 3.6 3.6 3.6 3.6 3.6 3.6 3.6 3.6 3.6 3.6 3.6 3.6 3.6 |");
        var report = new SkipReport();
        beats.Take(7).ToList().ForEach(beat => report.Add(beat, SkipReason.NoPlayablePlace));
        report.Add(beats[8], SkipReason.Tied);

        Assert.Equal(
            "Skipped 1 beat with a tied note: bar 1, beat 9. Untie them first (L). "
            + "Skipped 7 beats with a note that cannot be played there: bar 1, beat 1; bar 1, beat 2; bar 1, beat 3; bar 1, beat 4; bar 1, beat 5 and 2 more. "
            + "Choose another setting or another note, or a track whose strings reach that pitch.",
            report.Sentence());
        Assert.Equal("", new SkipReport().Sentence());
    }

    private static string SentenceFor(params Beat[] skipped)
    {
        var report = new SkipReport();
        foreach (var beat in skipped)
        {
            report.Add(beat, SkipReason.Tied);
        }

        return report.Sentence();
    }

    [Fact]
    public void Sentence_CountsBeatsAsTheStatusLineDoes_AndNamesASharedBeatOnce()
    {
        var eighths = Beats(":8 3.6 3.6 3.6 3.6 3.6 3.6 3.6 3.6 |");

        Assert.Contains("tied note: bar 1, beat 3. Untie", SentenceFor(eighths[4]), StringComparison.Ordinal);
        Assert.Contains("Skipped 2 beats with a tied note: bar 1, beat 3. Untie", SentenceFor(eighths[4], eighths[5]), StringComparison.Ordinal);
    }

    [Fact]
    public void Sentence_CountsTwoBeatsInSixEight()
    {
        var beats = Beats("\\ts 6 8 . :8 3.6 3.6 3.6 3.6 3.6 3.6 |");

        Assert.Contains("bar 1, beat 2. Untie", SentenceFor(beats[4]), StringComparison.Ordinal);
    }

    [Fact]
    public void Sentence_NamesTheSecondVoice()
    {
        var score = TestSongs.FromAlphaTex("\\track \"A\" \\voice :4 3.6 3.6 3.6 3.6 | \\voice :4 5.5 5.5 5.5 5.5 |");
        var beat = score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats[2];

        Assert.Contains("bar 1, beat 3, voice 2. Untie", SentenceFor(beat), StringComparison.Ordinal);
    }

    [Fact]
    public void Sentence_CountsTheBeatRightAfterASeptuplet()
    {
        var beats = Beats(":16 3.6 {tu 7} 3.6 {tu 7} 3.6 {tu 7} 3.6 {tu 7} 3.6 {tu 7} 3.6 {tu 7} 3.6 {tu 7} :4 3.6 3.6 3.6 |");

        Assert.Contains("bar 1, beat 2. Untie", SentenceFor(beats[7]), StringComparison.Ordinal);
    }

    [Fact]
    public void NoAdvice_NamesASettingThatOnlyThePitchToolsHave()
    {
        foreach (var reason in Enum.GetValues<SkipReason>())
        {
            string advice = SkipRules.FixFor(reason);

            Assert.DoesNotContain("octave", advice, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("smaller step", advice, StringComparison.Ordinal);
            Assert.DoesNotContain("Details", advice, StringComparison.Ordinal);
            Assert.DoesNotContain("Rolls and flams", advice, StringComparison.Ordinal);
        }
    }
}
