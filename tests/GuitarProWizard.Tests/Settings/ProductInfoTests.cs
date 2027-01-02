using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.SettingsChecks;

public class ProductInfoTests
{
    [Fact]
    public void DemoLimitsLine_NamesEveryLimit_AndTheBuyTooltipStartsWithIt()
    {
        Assert.Equal("Cut, transpose and print many Guitar Pro, MIDI and MusicXML songs at once, and edit them in the score or a piano roll.", ProductInfo.Description);
        Assert.Equal("This is the free Demo: it saves 5 songs in total, and Preview covers the first 10 songs of a folder. "
            + "PDF sheets carry a Demo line, the Editor does not save, export or print, and the catalogue, each riff once in all songs and the watch folder are only in the full version.", ProductInfo.DemoLimitsLine);
        Assert.StartsWith(ProductInfo.DemoLimitsLine, ProductInfo.BuyTooltip, StringComparison.Ordinal);
    }
}
