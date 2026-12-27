using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Pitch;

/// <summary>Tuning names as people type them, and the five-string bass with a high C (SS-QB-C03-C05).</summary>
public sealed class TuningNameTests
{
    private static readonly int[] HighCBass = [28, 33, 38, 43, 48];

    [Theory]
    [InlineData("Db standard", "C# standard")]
    [InlineData("Gb standard", "F# standard")]
    [InlineData("Ab standard", "G# standard")]
    [InlineData("bb standard", "A# standard")]
    [InlineData("Drop Db", "Drop C#")]
    [InlineData("Drop Eb", "Drop D#")]
    [InlineData("drop bb", "Drop A#")]
    [InlineData("Eb standard", "Eb standard")]
    [InlineData("D# standard", "Eb standard")]
    [InlineData("E standard", "Standard")]
    [InlineData("Half step down", "Eb standard")]
    [InlineData("Whole step down", "D standard")]
    public void ANameIsComparedByTheSpellingTheAppUses(string typed, string expected)
    {
        Assert.Equal(expected, Tunings.MainName(typed), ignoreCase: true);
    }

    [Fact]
    public void AFiveStringBassWithAHighC_HasItsOwnName()
    {
        Assert.Equal("Standard with high C", Tunings.NameOf(HighCBass, isBass: true));
        Assert.Contains(Tunings.NamedFor(5, isBass: true), named => named.Name == "Standard with high C" && named.LowToHigh.SequenceEqual(HighCBass));
        Assert.Equal("Standard", Tunings.NameOf([23, 28, 33, 38, 43], isBass: true));
    }
}
