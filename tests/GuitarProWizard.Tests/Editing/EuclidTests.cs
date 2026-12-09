using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class EuclidTests
{
    private static string Written(int hits, int steps, int rotation = 0) => string.Concat(Euclid.Pattern(hits, steps, rotation).Select(hit => hit ? 'x' : '.'));

    [Theory]
    [InlineData(3, 8, "x..x..x.")]
    [InlineData(5, 8, "x.xx.xx.")]
    [InlineData(7, 16, "x..x.x.x..x.x.x.")]
    [InlineData(4, 4, "xxxx")]
    [InlineData(1, 5, "x....")]
    public void KnownPatterns_AreSpreadAsEvenlyAsPossible(int hits, int steps, string expected) => Assert.Equal(expected, Written(hits, steps));

    [Fact]
    public void Rotation_MovesTheWholePatternLaterOrEarlier_RoundTheCircle()
    {
        Assert.Equal(".x..x..x", Written(3, 8, 1));
        Assert.Equal("..x..x.x", Written(3, 8, -1));
        Assert.Equal("x..x..x.", Written(3, 8, 8));
        Assert.Equal(Written(3, 8, 3), Written(3, 8, -5));
    }

    [Fact]
    public void NoHitsGiveRests_MoreHitsThanStepsGiveAllHits_AndNoStepsGiveNothing()
    {
        Assert.Equal("........", Written(0, 8));
        Assert.Equal("xxxx", Written(9, 4));
        Assert.Equal("........", Written(-2, 8));
        Assert.Empty(Euclid.Pattern(3, 0, 0));
    }

    [Fact]
    public void EveryPattern_HasExactlyTheHitsAskedFor()
    {
        for (int steps = 1; steps <= 32; steps++)
        {
            for (int hits = 0; hits <= steps; hits++)
            {
                Assert.Equal(hits, Euclid.Pattern(hits, steps, 0).Count(hit => hit));
            }
        }
    }
}
