using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.SettingsChecks;

public class ProductInfoTests
{
    [Fact]
    public void DemoLimitsLine_NamesBothLimits_AndTheBuyTooltipStartsWithIt()
    {
        Assert.Equal("Cut, transpose and print many Guitar Pro, MIDI and MusicXML songs at once, and edit them in the score or a piano roll.", ProductInfo.Description);
        Assert.Equal("This is the free Demo: it saves 5 songs in total, Preview covers the first 10 songs of a folder, and the Editor does not save, export or print.", ProductInfo.DemoLimitsLine);
        Assert.StartsWith(ProductInfo.DemoLimitsLine, ProductInfo.BuyTooltip, StringComparison.Ordinal);
    }
}
