using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Pitch;

public sealed class PitchRemapTests
{
    private const int D2 = 38;
    private const int G2 = 43;
    private const int A2 = 45;

    private static PitchRemap Table(string text)
    {
        Assert.True(PitchRemap.TryParse(text, out var table, out string error), error);
        return table;
    }

    private static int[] Map(PitchRemap table, int? lowestBefore, params int[] pitches) => table.MapBeat(pitches, lowestBefore);

    [Fact]
    public void PitchClassRule_MovesEveryOctaveOfTheNoteAndKeepsTheOctaveNumber()
    {
        // D>G: D2 (38) and D4 (62) become G2 (43) and G4 (67); other notes stay.
        Assert.Equal([43, 67, 40], Map(Table("D>G"), null, 38, 62, 40));
    }

    [Fact]
    public void ExactPitchRule_MovesOnlyThatPitchAndBeatsAPitchClassRule()
    {
        // D>G for every D, but D2 goes to A2 instead.
        Assert.Equal([A2, 67], Map(Table("D>G, D2>A2"), null, D2, 62));
    }

    [Fact]
    public void ChainedRules_ReadTheOriginalPitches_SoNothingMerges()
    {
        // D2>G2 and G2>A2 at once: D2 becomes G2 and G2 becomes A2 (not A2 and A2).
        Assert.Equal([G2, A2], Map(Table("D2>G2, G2>A2"), null, D2, G2));
        Assert.Equal([G2, A2], Map(Table("D>G, G>A"), null, D2, G2));
    }

    [Fact]
    public void IntervalRule_ChangesTheStepFromTheBeatBefore_InTheSameDirection()
    {
        var table = Table("M3>P4, m3>P4");
        // Up a major third from C3 (48) to E3 (52) becomes up a fourth, F3 (53); down a minor third from 48 to 45 becomes down a fourth, 43.
        Assert.Equal([53], Map(table, 48, 52));
        Assert.Equal([43], Map(table, 48, 45));
        // A step with no rule, or no beat before, stays; the other notes of a chord move with its lowest note.
        Assert.Equal([55], Map(table, 48, 55));
        Assert.Equal([52], Map(table, null, 52));
        Assert.Equal([53, 60], Map(table, 48, 52, 59));
    }

    [Fact]
    public void IntervalRule_ReadsTheOriginalPitchOfTheBeatBefore()
    {
        // C3 E3 G3 with M3>P4, m3>P5: the E3 step is a M3 from the original C3, the G3 step a m3 from the original E3 (not from the new F3).
        var table = Table("M3>P4, m3>P5");
        Assert.Equal([53], Map(table, 48, 52));
        Assert.Equal([59], Map(table, 52, 55));
    }

    [Theory]
    [InlineData("")]
    [InlineData("D>")]
    [InlineData("D>G2")]
    [InlineData("D2>M3")]
    [InlineData("H>G")]
    [InlineData("D>G, D>A")]
    public void TryParse_RefusesWhatIsNotARuleSet(string text)
    {
        Assert.False(PitchRemap.TryParse(text, out _, out string error));
        Assert.NotEqual("", error);
    }

    [Fact]
    public void Text_ParsesBackToTheSameRules()
    {
        var table = Table("d>g; D2 -> G2\nM3>P4, Bb>C#");
        Assert.Equal("D>G, D2>G2, M3>P4, A#>C#", table.Text);
        Assert.Equal(table.Rules, Table(table.Text).Rules);
    }
}
