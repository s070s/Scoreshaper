using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.SettingsChecks;

public class ProductInfoTests
{
    [Fact]
    public void DemoLimitsLine_NamesBothLimits_AndTheBuyTooltipStartsWithIt()
    {
        Assert.Equal("Cut, transpose, convert and edit Guitar Pro and MIDI songs, and turn recordings into tab", ProductInfo.Description);
        Assert.Equal("This is the free Demo: Process saves 10 songs per run, and the Editor does not save.", ProductInfo.DemoLimitsLine);
        Assert.StartsWith(ProductInfo.DemoLimitsLine, ProductInfo.BuyTooltip, StringComparison.Ordinal);
    }
}
