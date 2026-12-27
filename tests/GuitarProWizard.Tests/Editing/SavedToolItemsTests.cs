using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

[Collection(PatternStoreCollection.Name)]
public sealed class SavedToolItemsTests : IDisposable
{
    private readonly TempFolder folder = new("saveditems");
    private readonly KeyswitchMapStore keyswitchStore = KeyswitchTool.Store;
    private readonly PatternLibraryStore patternStore = PatternLibraryTool.Store;

    public SavedToolItemsTests()
    {
        KeyswitchTool.Store = new KeyswitchMapStore(folder.Path);
        PatternLibraryTool.Store = new PatternLibraryStore(folder.Path, withBuiltIn: false);
    }

    public void Dispose()
    {
        KeyswitchTool.Store = keyswitchStore;
        PatternLibraryTool.Store = patternStore;
        folder.Dispose();
    }

    private static EditorTool Tool(string id) => EditorTools.Registry.ForId(id)!;

    [Fact]
    public void SettingRows_HaveNoProgrammerNotesInTheirLabels_TheExplanationIsATooltip()
    {
        foreach (string id in new[] { "tuning", "keyswitch", "polymeter", "random-pattern", "ostinato", "euclid-pattern" })
        {
            var tool = Tool(id);

            Assert.DoesNotContain(tool.Fields, field => field.Label.Contains("none =") || field.Label.Contains("not for the bar") || field.Label.Contains("Euclidean;") || field.Label.Contains("negative ="));
        }

        Assert.Equal("Pitch of a hit", Tool("polymeter").Fields.Single(field => field.Key == "pitch").Label);
        Assert.Contains("Drum sound", Tool("polymeter").Fields.Single(field => field.Key == "pitch").Explanation);
        Assert.Contains("keyswitch", Tool("keyswitch").Fields.Single(field => field.Key == "map").Explanation);
    }

    [Fact]
    public void EveryToolRow_KeepsOnlyAUnitInBrackets_TheExplanationIsAHintLine()
    {
        string[] units = ["%", "cents", "ticks", "steps", "grid steps", "BPM", "ms"];
        var bracketed = EditorTools.Registry.All.SelectMany(tool => tool.Fields).Select(field => field.Label).Where(label => label.Contains('(')).Distinct().ToList();

        Assert.All(bracketed, label => Assert.Contains(units, unit => label.EndsWith($"({unit})", StringComparison.Ordinal)));
    }

    [Fact]
    public void SavedMaps_SaveTheTypedMapWithItsLeadTime_AndLoadPutsBoth_AndTheDoRowKeepsOnlyTheSongActions()
    {
        var tool = Tool("keyswitch");
        var saved = tool.SavedItems!;
        var defaults = ToolValues.Defaults(tool.Fields);

        Assert.Equal(["Add keyswitches", "Remove keyswitches", "Only set the track's map"], tool.Fields.Single(field => field.Key == "keyswitchAction").Choices);
        Assert.Equal("Check a technique under Map first, then save.", saved.Save("Strings", defaults));
        Assert.Equal("", saved.Save("Strings", defaults.With("map", "Palm mute=C1").With("lead", "30")));
        var (loaded, problem) = saved.Load("strings", defaults);

        Assert.Equal("", problem);
        Assert.Equal("Palm mute=C1", loaded.Text("map"));
        Assert.Equal("30", loaded.Text("lead"));
        Assert.Equal("", saved.Delete("Strings"));
        Assert.Empty(saved.Names);
    }

    [Fact]
    public void LibraryPatterns_OfAGeneratorTool_SaveItsSettings_AndLoadPutsThemBack_OnlyForThatTool()
    {
        var strum = Tool("strum");
        var saved = strum.SavedItems!;
        var defaults = ToolValues.Defaults(strum.Fields);
        var rhythm = defaults.With("rhythm", "D-DU");

        Assert.Equal(["libraryAction", "libraryName"], saved.ReplacedKeys);
        Assert.Equal("", saved.Save("Push", rhythm));
        Assert.Equal(["Push"], saved.Names);
        Assert.Empty(Tool("arpeggio").SavedItems!.Names);
        var (loaded, problem) = saved.Load("Push", defaults);

        Assert.Equal("", problem);
        Assert.Equal("D-DU", loaded.Text("rhythm"));
        Assert.Equal("", saved.Rename("Push", "Drive"));
        Assert.Equal("", saved.Delete("Drive"));
        Assert.Empty(saved.Names);
    }

    [Theory]
    [InlineData("polymeter")]
    [InlineData("polyrhythm")]
    public void PolymeterAndPolyrhythm_HaveSavedPatternsLikeTheOtherGenerators_AndHideTheTwoOldRows(string id)
    {
        var tool = Tool(id);
        var saved = tool.SavedItems!;

        Assert.NotNull(saved);
        Assert.Equal(["libraryAction", "libraryName"], saved.ReplacedKeys);
        Assert.Equal("", saved.Save("Mine", ToolValues.Defaults(tool.Fields)));
        Assert.Equal(["Mine"], saved.Names);
        Assert.Equal("", saved.Rename("Mine", "Yours"));
        Assert.Equal("", saved.Delete("Yours"));
    }
}
