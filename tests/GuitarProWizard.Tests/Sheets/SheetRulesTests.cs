using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Sheets;

public class SheetRulesTests
{
    [Theory]
    [InlineData(true, 0, true)]
    [InlineData(true, 3, false)]
    [InlineData(false, 0, false)]
    public void FitTwoBars_AppliesOnlyWhenOnAndBarsPerLineIsZero(bool fitTwoBars, int barsPerLine, bool applies)
    {
        var sheets = new SheetSettings { FitTwoBarsPerLine = fitTwoBars, BarsPerLine = barsPerLine };

        Assert.Equal(applies, SheetRules.FitTwoBarsApplies(sheets));
    }
}
