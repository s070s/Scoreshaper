using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>A measured speed counts for the same work, also for another folder.</summary>
public sealed class SpeedKeyTests
{
    [Fact]
    public void TheFoldersAndTheChosenKeys_DoNotChangeTheKey()
    {
        var settings = new WizardSettings();
        string before = PersonalSettings.SpeedKey(settings);
        settings.Input.InputFolder = @"C:\Songs";
        settings.Output.OutputFolder = @"C:\Out";
        settings.Input.KeyChoices.Add(new KeyChoice { File = "a.gp", Key = "C", Stamp = "1" });

        Assert.Equal(before, PersonalSettings.SpeedKey(settings));
        Assert.Single(settings.Input.KeyChoices);
    }

    [Fact]
    public void SheetsBarsPerPartAndPracticeSpeeds_ChangeTheKey()
    {
        string before = PersonalSettings.SpeedKey(new WizardSettings());
        var sheets = new WizardSettings();
        sheets.Sheets.MakeSheets = !sheets.Sheets.MakeSheets;
        var bars = new WizardSettings();
        bars.Split.BarsPerPart += 1;
        var speeds = new WizardSettings();
        speeds.Practice.Speeds = "70, 100";

        Assert.NotEqual(before, PersonalSettings.SpeedKey(sheets));
        Assert.NotEqual(before, PersonalSettings.SpeedKey(bars));
        Assert.NotEqual(before, PersonalSettings.SpeedKey(speeds));
    }

    [Fact]
    public void TheWindow_KeepsTheSpeedUnderThatKey()
    {
        Assert.Contains("workPerSecondBySettings[PersonalSettings.SpeedKey(runSettings)] = speed;", AppSource.File("ViewModels", "MainViewModel.Run.cs"));
        Assert.Contains("PersonalSettings.SpeedKey(Settings.ToSettings())", AppSource.File("ViewModels", "MainViewModel.FrontPage.cs"));
    }
}
