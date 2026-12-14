using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.SettingsChecks;

public sealed class PersonalSettingsTests
{
    [Fact]
    public void CopyInto_KeepsBackupMinutesDragGapCoresVerifyAndAddonCheckOfThePerson()
    {
        var current = new WizardSettings { CheckedAddonVersion = "1.2.3" };
        current.Output.BackupMinutes = 1;
        current.Output.DragGapBars = 2;
        current.Run.ParallelFiles = false;
        current.Run.ValidateOutputs = false;
        WizardSettings preset = BuiltInPresets.Create(BuiltInPresets.DefaultPresetName);

        PersonalSettings.CopyInto(preset, current);

        Assert.Equal(1, preset.Output.BackupMinutes);
        Assert.Equal(2, preset.Output.DragGapBars);
        Assert.False(preset.Run.ParallelFiles);
        Assert.False(preset.Run.ValidateOutputs);
        Assert.Equal("1.2.3", preset.CheckedAddonVersion);
    }

    [Theory]
    [InlineData("BackupMinutes", true)]
    [InlineData("DragGapBars", true)]
    [InlineData("ParallelFiles", true)]
    [InlineData("ValidateOutputs", false)]
    [InlineData("IncludeSubfolders", false)]
    [InlineData("IncludeMidi", false)]
    [InlineData("BarsPerPart", false)]
    [InlineData(null, false)]
    public void DoesNotChangeRunOutput_IsTrueOnlyForSettingsTheOutputNeverReads(string? propertyName, bool expected)
    {
        Assert.Equal(expected, PersonalSettings.DoesNotChangeRunOutput(propertyName));
    }

    [Fact]
    public void CopyInto_DoesNotTouchWhatThePresetDecides()
    {
        var current = new WizardSettings();
        WizardSettings preset = BuiltInPresets.Create(BuiltInPresets.DefaultPresetName);
        int splitBefore = preset.Split.BarsPerPart;

        PersonalSettings.CopyInto(preset, current);

        Assert.Equal(splitBefore, preset.Split.BarsPerPart);
    }
}
