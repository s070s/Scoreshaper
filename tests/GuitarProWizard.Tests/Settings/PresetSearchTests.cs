using GuitarProWizard.Core.Settings;

// Not namespace ...Tests.Settings: that name would hide the "Settings" variables of the other tests.
namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>The search box above the 42 presets: names and descriptions are searched as the buyer types.</summary>
public sealed class PresetSearchTests
{
    private static List<string> NamesFor(string searchText) =>
        BuiltInPresets.Names.Select(PresetGuide.Describe).Where(preset => PresetSearch.Matches(preset, searchText)).Select(preset => preset.Name).ToList();

    [Fact]
    public void EmptySearch_KeepsEveryPreset()
    {
        Assert.Equal(BuiltInPresets.Names.Count, NamesFor("").Count);
        Assert.Equal(BuiltInPresets.Names.Count, NamesFor("   ").Count);
    }

    [Fact]
    public void DropD_FindsOnlyTheDropDPreset()
    {
        Assert.Equal(["Songs retuned to Drop D"], NamesFor("drop d"));
    }

    [Fact]
    public void Search_IgnoresLetterCaseAndExtraSpaces()
    {
        Assert.Equal(NamesFor("drop d"), NamesFor("  DROP   d "));
    }

    [Theory]
    [InlineData("midi", "Whole songs as MIDI files")]
    [InlineData("tab", "Whole songs as Guitar Pro files")]
    [InlineData("sheet", BuiltInPresets.PrintableSheetsPresetName)]
    [InlineData("sheet", BuiltInPresets.PrintableSheetsPerInstrumentPresetName)]
    [InlineData("print", BuiltInPresets.PrintableSheetsPresetName)]
    public void Search_FindsThePresetByAWordOfItsNameOrDescription(string searchText, string expectedPreset)
    {
        Assert.Contains(expectedPreset, NamesFor(searchText));
    }

    [Fact]
    public void ANonsenseWord_FindsNothing()
    {
        Assert.Empty(NamesFor("zzqxj"));
    }

    [Fact]
    public void PrintableSheets_AreInTheirOwnGroup()
    {
        Assert.Equal(PresetGuide.PrintSheetsGroup, PresetGuide.Describe(BuiltInPresets.PrintableSheetsPresetName).Group);
        Assert.Equal(PresetGuide.PrintSheetsGroup, PresetGuide.Describe(BuiltInPresets.PrintableSheetsPerInstrumentPresetName).Group);
        Assert.Equal("Print sheets", PresetGuide.PrintSheetsGroup);
    }

    [Fact]
    public void EveryQuickChoiceShowsAtLeastOneBuiltInPreset()
    {
        var groupsInUse = BuiltInPresets.Names.Select(name => PresetGuide.Describe(name).Group).ToHashSet();

        Assert.Equal(["Practice parts", "Whole songs", "Instruments", "Key and tuning"], PresetGuide.QuickChoices.Select(choice => choice.Label));
        Assert.All(PresetGuide.QuickChoices, choice => Assert.Contains(choice.Groups, groupsInUse.Contains));
    }

    [Fact]
    public void TheGroupNameIsSearchedToo()
    {
        PresetInfo sheets = PresetGuide.Describe(BuiltInPresets.PrintableSheetsPresetName);

        Assert.True(PresetSearch.Matches(sheets, "print sheets"));
    }

    [Fact]
    public void TheAddedTwoFormatsSentenceIsNotSearched()
    {
        PresetInfo preset = BuiltInPresets.Names.Select(PresetGuide.Describe).First(info => info.Description.Contains(PresetGuide.TwoFormatsText));

        Assert.False(PresetSearch.Matches(preset, "saves each file"));
        Assert.True(NamesFor("midi").Count < BuiltInPresets.Names.Count / 2);
        Assert.True(NamesFor("guitar").Count < BuiltInPresets.Names.Count / 2);
    }
}
