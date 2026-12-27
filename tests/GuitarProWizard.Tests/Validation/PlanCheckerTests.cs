using GuitarProWizard.Core.Splitting;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Tests.Validation;

/// <summary>The check of a cut song: it must still find a bar that is written twice or lost.</summary>
public class PlanCheckerTests
{
    private const int BarCount = 4;
    private static readonly bool[] EveryBarHasMusic = [false, false, false, false];

    private static PartPlan Part(int number, params int[] bars) => new() { PartNumber = number, Bars = [.. bars] };

    [Fact]
    public void ABarInTwoParts_WouldBeWrittenTwice()
    {
        string problem = PlanChecker.Check(BarCount, [Part(1, 0, 1, 2), Part(2, 2, 3)], new HashSet<int>(), EveryBarHasMusic);

        Assert.Equal("Bar 3 would be written twice (part 2).", problem);
    }

    [Fact]
    public void ABarWithMusicInNoPart_WouldBeLost()
    {
        string problem = PlanChecker.Check(BarCount, [Part(1, 0, 1), Part(2, 3)], new HashSet<int>(), EveryBarHasMusic);

        Assert.Equal("Bar 3 would be lost (it has music but is in no part).", problem);
    }

    [Fact]
    public void ABarInNoPart_IsFine_WhenRemovedOnPurposeOrEmpty()
    {
        List<PartPlan> parts = [Part(1, 0, 1), Part(2, 3)];
        bool[] thirdIsEmpty = [false, false, true, false];

        Assert.Equal("", PlanChecker.Check(BarCount, parts, new HashSet<int> { 2 }, EveryBarHasMusic));
        Assert.Equal("", PlanChecker.Check(BarCount, parts, new HashSet<int>(), thirdIsEmpty));
    }
}
