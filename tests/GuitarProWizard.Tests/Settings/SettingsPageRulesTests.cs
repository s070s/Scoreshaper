using System.Text.RegularExpressions;
using System.Xml.Linq;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>The pages of All settings, the key of a Preview and the preset that "Reset to the preset" goes back to.</summary>
public sealed partial class SettingsPageRulesTests
{
    [GeneratedRegex(@"ConverterParameter=(\d+)\}")]
    private static partial Regex PageNumber();

    [GeneratedRegex(@"^\{Binding Errors\[([^\]]+)\]\}$")]
    private static partial Regex ErrorKey();

    [Fact]
    public void EveryRedLine_IsOnThePageItsFieldGives()
    {
        XDocument page = AppSource.XamlFiles().Single(file => file.Name == "SettingsPage.xaml").Document;
        var pages = page.Descendants()
            .Where(element => element.Attribute("Visibility")?.Value.Contains("SelectedSettingsTab", StringComparison.Ordinal) == true);
        int keys = 0;
        foreach (XElement shownPage in pages)
        {
            int number = int.Parse(PageNumber().Match(shownPage.Attribute("Visibility")!.Value).Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            var values = shownPage.DescendantsAndSelf().Attributes().Select(attribute => ErrorKey().Match(attribute.Value));
            foreach (Match key in values.Where(match => match.Success))
            {
                keys++;
                Assert.Equal((key.Groups[1].Value, number), (key.Groups[1].Value, SettingFieldPages.Of(key.Groups[1].Value)));
            }
        }

        Assert.True(keys > 30, $"Only {keys} red lines were found.");
        Assert.Contains("TabOf(string field) => SettingFieldPages.Of(field);", AppSource.File("ViewModels", "MainViewModel.cs"));
    }

    [Theory]
    [InlineData("SongsAndFiles", SettingFieldPages.SongsAndFiles)]
    [InlineData("Split", SettingFieldPages.Split)]
    [InlineData("Repeats", SettingFieldPages.Repeats)]
    [InlineData("Tracks", SettingFieldPages.Tracks)]
    [InlineData("Pitch", SettingFieldPages.Pitch)]
    [InlineData("Notation", SettingFieldPages.Notation)]
    [InlineData("Output", SettingFieldPages.Output)]
    [InlineData("Library", SettingFieldPages.Library)]
    public void ThePageNumbers_AreThoseOfTheAppsList(string name, int number) =>
        Assert.Contains($"public const int {name} = {number};", AppSource.File("ViewModels", "SettingsPages.cs"));

    [Fact]
    public void RunKey_IgnoresWhatNoRunReads()
    {
        var settings = BuiltInPresets.Create(BuiltInPresets.DefaultPresetName);
        string before = PersonalSettings.RunKey(settings);

        settings.SeenTips.Add("drag");
        settings.Look.MainColour = LookColour.Windows;
        settings.Sound.BankPath = @"C:\bank.sf2";
        settings.MidiInput.RecordOffsetMilliseconds = 20;
        settings.Editor.RecentSongs.Add(@"C:\song.gp");
        settings.Output.BackupMinutes += 1;
        settings.Output.DragGapBars += 1;

        Assert.Equal(before, PersonalSettings.RunKey(settings));
        settings.Split.BarsPerPart += 1;
        Assert.NotEqual(before, PersonalSettings.RunKey(settings));
        Assert.Contains("PersonalSettings.RunKey(Settings.ToSettings())", AppSource.File("ViewModels", "MainViewModel.RunSize.cs"));
    }

    [Fact]
    public void ThePresetToGoBackTo_IsKeptWithTheSettings()
    {
        using var temp = new TempFolder("preset-back");
        var store = new SettingsStore(temp.Path);
        var settings = BuiltInPresets.Create(BuiltInPresets.DefaultPresetName);
        settings.PresetName = BuiltInPresets.CustomPresetName;
        settings.PresetBeforeCustom = "Mine";

        store.SaveLast(settings);

        Assert.Equal("Mine", store.LoadLast().PresetBeforeCustom);
        var preset = BuiltInPresets.Create(BuiltInPresets.DefaultPresetName);
        PersonalSettings.CarryIntoPreset(preset, settings, settings, BuiltInPresets.DefaultPresetName);
        Assert.Equal("Mine", preset.PresetBeforeCustom);
        Assert.Contains("Settings.CurrentSettings.PresetBeforeCustom = SelectedPreset ?? \"\";",
            AppSource.Method(AppSource.File("ViewModels", "MainViewModel.cs"), "private void MarkAsCustom("));
    }

    [Fact]
    public void ALinkInALineThatCanBeHidden_SaysWhetherItTakesTab()
    {
        var links = AppSource.XamlFiles()
            .SelectMany(file => file.Document.Descendants().Where(element => element.Name.LocalName == "Hyperlink"))
            .Where(link => link.Ancestors().Any(line => line.Name.LocalName == "TextBlock" && line.Attribute("Visibility") is not null))
            .ToList();

        Assert.NotEmpty(links);
        Assert.All(links, link => Assert.NotNull(link.Attribute("Focusable")));
    }
}
