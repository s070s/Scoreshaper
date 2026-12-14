using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class ToolSettingsStoreTests
{
    private static readonly IReadOnlyList<ToolField> Fields =
    [
        ToolField.Number("steps", "Semitones", 2, 1, 24),
        ToolField.Choice("way", "Direction", "Up", "Up", "Down"),
        ToolField.Toggle("keep", "Keep rhythm", true),
    ];

    private static EditorTool SampleTool(string id) =>
        new(id, "Sample", "Test", new EditorKey("F5", false, false, EditorAction.Rest, "Tools", "Sample"), (_, _) => EditResult.Done([])) { Fields = Fields };

    [Fact]
    public void Load_ToolNeverUsed_GivesTheFieldDefaults()
    {
        using var folder = new TempFolder("tools");

        var values = new ToolSettingsStore(folder.Path).Load(SampleTool("sample"));

        Assert.Equal(2, values.Int("steps"));
        Assert.Equal("Up", values.Text("way"));
        Assert.True(values.Flag("keep"));
    }

    [Fact]
    public void Load_AnOldRollSwingOf0To66IsConvertedOnceToTheAmountOf50To75()
    {
        using var folder = new TempFolder("tools");
        File.WriteAllText(Path.Combine(folder.Path, "tool-settings.json"), "{\"arpeggio\":{\"swing\":\"66\"},\"groove-and-swing\":{\"swing\":\"0\"}}");

        var store = new ToolSettingsStore(folder.Path);

        Assert.Equal(66, store.Load(EditorTools.Registry.ForId("arpeggio")!).Int("swingAmount"));
        Assert.Equal(50, store.Load(EditorTools.Registry.ForId("groove-and-swing")!).Int("swingAmount"));
    }

    [Fact]
    public void SaveThenLoad_RestoresTheValuesPerTool_AlsoInANewStore()
    {
        using var folder = new TempFolder("tools");
        var store = new ToolSettingsStore(folder.Path);
        store.Save("sample", ToolValues.Defaults(Fields).With("steps", "7").With("way", "Down").With("keep", "false"));

        var again = new ToolSettingsStore(folder.Path);

        var sample = again.Load(SampleTool("sample"));
        Assert.Equal(7, sample.Int("steps"));
        Assert.Equal("Down", sample.Text("way"));
        Assert.False(sample.Flag("keep"));
        Assert.Equal(2, again.Load(SampleTool("other")).Int("steps"));
    }

    [Fact]
    public void Load_SavedValueThatNoLongerFits_GetsItsDefault_AndDamagedFileGivesDefaults()
    {
        using var folder = new TempFolder("tools");
        new ToolSettingsStore(folder.Path).Save("sample", ToolValues.Defaults(Fields).With("steps", "99").With("way", "Sideways"));

        var values = new ToolSettingsStore(folder.Path).Load(SampleTool("sample"));
        File.WriteAllText(Path.Combine(folder.Path, "tool-settings.json"), "{ not json");
        var fromDamaged = new ToolSettingsStore(folder.Path).Load(SampleTool("sample"));

        Assert.Equal(2, values.Int("steps"));
        Assert.Equal("Up", values.Text("way"));
        Assert.Equal(2, fromDamaged.Int("steps"));
    }

    private static EditorTool KeyedTool(params string[] words) =>
        new("keyed", "Keyed", "Test", new EditorKey("F5", false, false, EditorAction.Rest, "Tools", "Keyed"), (_, _) => EditResult.Done([]))
        {
            Fields = [ToolField.Choice("unit", "Unit", words[0], words).WithKeys("eighths", "sixteenths")],
        };

    [Fact]
    public void Save_AChoiceWithKeys_WritesItsKey_NotTheShownWords()
    {
        using var folder = new TempFolder("tools");
        var tool = KeyedTool("Eighth notes", "Sixteenth notes");

        new ToolSettingsStore(folder.Path).Save(tool, new ToolValues().With("unit", "Sixteenth notes"));

        string file = File.ReadAllText(Path.Combine(folder.Path, "tool-settings.json"));
        Assert.Contains("sixteenths", file, StringComparison.Ordinal);
        Assert.DoesNotContain("Sixteenth notes", file, StringComparison.Ordinal);
    }

    [Fact]
    public void Load_AfterTheChoiceIsReworded_StillGivesTheSameChoice()
    {
        using var folder = new TempFolder("tools");
        new ToolSettingsStore(folder.Path).Save(KeyedTool("Eighth notes", "Sixteenth notes"), new ToolValues().With("unit", "Sixteenth notes"));

        var reworded = new ToolSettingsStore(folder.Path).Load(KeyedTool("1/8", "1/16"));

        Assert.Equal("1/16", reworded.Text("unit"));
    }

    [Fact]
    public void Load_AFileSavedBeforeTheKeys_ReadsTheShownWordOnce_AndSavesTheKeyNext()
    {
        using var folder = new TempFolder("tools");
        File.WriteAllText(Path.Combine(folder.Path, "tool-settings.json"), """{"keyed":{"unit":"Sixteenth notes"}}""");
        var tool = KeyedTool("Eighth notes", "Sixteenth notes");
        var store = new ToolSettingsStore(folder.Path);

        var loaded = store.Load(tool);
        store.Save(tool, loaded);

        Assert.Equal("Sixteenth notes", loaded.Text("unit"));
        Assert.Equal("1/16", new ToolSettingsStore(folder.Path).Load(KeyedTool("1/8", "1/16")).Text("unit"));
    }

    [Fact]
    public void EveryToolChoiceWithKeys_HasOneDistinctKeyPerChoice_ThatIsNoOtherChoicesShownWord()
    {
        var keyed = AllChoiceFields().Where(field => field.ChoiceKeys is not null).ToList();

        Assert.NotEmpty(keyed);
        Assert.All(keyed, field =>
        {
            Assert.Equal(field.Choices!.Count, field.ChoiceKeys!.Count);
            Assert.Equal(field.ChoiceKeys.Count, field.ChoiceKeys.Distinct().Count());
            for (int index = 0; index < field.Choices.Count; index++)
            {
                // A key that is also a shown word of another choice would be read as that choice from a file saved before the keys.
                Assert.DoesNotContain(field.Choices.Where((_, other) => other != index), word => word == field.ChoiceKeys[index]);
            }
        });
    }

    [Fact]
    public void EveryToolChoice_SavesAFixedKey_OrIsMarkedAsNamesOfData()
    {
        var withoutKeys = AllChoiceFields().Where(field => field.ChoiceKeys is null && !field.ChoicesAreNames).Select(field => field.Key + ": " + field.Label).ToList();

        Assert.True(withoutKeys.Count == 0, "These drop-downs save their shown words; give them WithKeys(...) or NamesAreData(): " + string.Join("; ", withoutKeys));
    }

    private static IEnumerable<ToolField> AllChoiceFields() =>
        EditorTools.Registry.All.SelectMany(tool => tool.Fields).Where(field => field.Kind == ToolFieldKind.Choice);

    [Theory]
    [InlineData("steps", "0", false)]
    [InlineData("steps", "24", true)]
    [InlineData("steps", "two", false)]
    [InlineData("way", "Down", true)]
    [InlineData("way", "Left", false)]
    [InlineData("keep", "maybe", false)]
    public void Field_Problem_SaysWhenATextDoesNotSuit(string key, string text, bool isGood)
    {
        var field = Fields.Single(candidate => candidate.Key == key);

        Assert.Equal(isGood, field.Problem(text).Length == 0);
    }
}
