using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Tests.Export;

public class TimeLimitTests
{
    [Fact]
    public void Run_ReturnsResult()
    {
        Assert.Equal(42, TimeLimit.Run(() => 42, "x"));
    }

    [Fact]
    public void Run_PassesOnErrors()
    {
        Assert.Throws<FormatException>(() => TimeLimit.Run<int>(() => throw new FormatException("bad"), "x"));
    }

    [Fact]
    public void Run_CountsStuckWorkUntilItEnds()
    {
        using var release = new ManualResetEventSlim();
        int before = TimeLimit.StuckCount;

        Assert.Throws<InvalidDataException>(() => TimeLimit.Run(() => release.Wait(Timeout.Infinite), "x", TimeSpan.FromMilliseconds(50)));
        Assert.Equal(before + 1, TimeLimit.StuckCount);

        release.Set();
        SpinWait.SpinUntil(() => TimeLimit.StuckCount == before, TimeSpan.FromSeconds(5));
        Assert.Equal(before, TimeLimit.StuckCount);
    }
}
