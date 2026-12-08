using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.SettingsChecks;

public sealed class DragGapSettingTests
{
    [Fact]
    public void DragGapBars_IsNoneByDefault()
    {
        Assert.Equal(0, new WizardSettings().Output.DragGapBars);
        Assert.Equal(0, BuiltInPresets.Create(BuiltInPresets.DefaultPresetName).Output.DragGapBars);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(4, 4)]
    [InlineData(5, 0)]
    [InlineData(-1, 0)]
    [InlineData(1000, 0)]
    public void DragGapBars_OutOfRangeReadsAsNone(int written, int expected)
    {
        var output = new OutputSettings { DragGapBars = written };

        Assert.Equal(expected, output.DragGapBars);
    }

    [Fact]
    public void SettingsFile_WithoutTheGap_ReadsNone_AndKeepsAChosenGap_AndIgnoresABadOne()
    {
        using var temp = new TempFolder("draggap");
        string file = Path.Combine(temp.Path, "settings.json");

        File.WriteAllText(file, "{ \"Output\": { \"FolderPerSong\": false } }");
        Assert.Equal(0, new SettingsStore(temp.Path).LoadLast().Output.DragGapBars);

        File.WriteAllText(file, "{ \"Output\": { \"DragGapBars\": 3 } }");
        Assert.Equal(3, new SettingsStore(temp.Path).LoadLast().Output.DragGapBars);

        File.WriteAllText(file, "{ \"Output\": { \"DragGapBars\": 12 } }");
        Assert.Equal(0, new SettingsStore(temp.Path).LoadLast().Output.DragGapBars);
    }

    [Fact]
    public void DragGapBars_IsSavedInTheSettingsFile()
    {
        using var temp = new TempFolder("draggap");
        var settings = new WizardSettings();
        settings.Output.DragGapBars = 2;
        var store = new SettingsStore(temp.Path);

        store.SaveLast(settings);

        Assert.Equal(2, new SettingsStore(temp.Path).LoadLast().Output.DragGapBars);
    }
}
