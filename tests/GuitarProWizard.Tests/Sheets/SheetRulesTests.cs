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

    [Fact]
    public void FitTwoBars_DoesNotApplyToLargeNotes()
    {
        var sheets = new SheetSettings { FitTwoBarsPerLine = true, BarsPerLine = 0, NoteSize = SheetNoteSize.Large };

        Assert.False(SheetRules.FitTwoBarsApplies(sheets));
    }

    [Fact]
    public void TheSettingsPage_GreysTheSwitchForLargeNotes_AndRenewsItWithTheNoteSize()
    {
        string sheets = Editing.AppSource.File("ViewModels", "SettingsViewModel.Sheets.cs");
        string noteSize = Editing.AppSource.Method(sheets, "public SheetNoteSize SheetNoteSize");

        Assert.Contains("SheetBarsPerLine == 0 && SheetNoteSize == SheetNoteSize.Normal;", sheets);
        Assert.Contains("OnPropertyChanged(nameof(UsesFitTwoBars));", noteSize);
        Assert.Contains("\"Used when Note size is Normal and Bars per line is 0.\"", Editing.AppSource.File("ViewModels", "SettingsTexts.cs"));
    }
}
