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
}
