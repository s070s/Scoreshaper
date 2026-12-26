using System.Text.Json.Nodes;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>
/// The settings.json, presets.json and built-in preset files that version 2.5.0 wrote (checked in under Settings/Version250, made with the
/// 2.5.0 build) must open in this version without a message and with every value, so an update never loses someone's setup.
/// Never edit the sample files: they are what 2.5.0 saved.
/// </summary>
public sealed class SettingsFromVersion250Tests
{
    /// <summary>The settings this version added after 2.5.0; a 2.5.0 file does not have them, so they load their defaults.</summary>
    private static readonly string[] AddedAfter250 = ["/Editor/HideEmptyStaves", "/Editor/ColourVoices", "/Editor/EditOneVoice", "/Editor/HideEmptyRests", "/Editor/MultiBarRests", "/Editor/ConcertPitch", "/Editor/RollBendLimits", "/Editor/RollScaleFromGuess"];

    private static string SampleFile(string fileName)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return Path.Combine(folder.FullName, "tests", "GuitarProWizard.Tests", "Settings", "Version250", fileName);
    }

    /// <summary>Every value of the old file that is missing or different in the file this version writes after loading it.</summary>
    private static void CollectLostValues(string path, JsonNode? old, JsonNode? current, List<string> lost)
    {
        if (old is JsonObject oldObject)
        {
            foreach (var (name, oldValue) in oldObject)
            {
                JsonNode? currentValue = current is JsonObject currentObject && currentObject.TryGetPropertyValue(name, out var found) ? found : null;
                CollectLostValues($"{path}/{name}", oldValue, currentValue, lost);
            }

            return;
        }

        if (old?.ToJsonString() != current?.ToJsonString())
        {
            lost.Add($"{path}: {old?.ToJsonString()} became {current?.ToJsonString()}");
        }
    }

    private static List<string> ValuesLostBySaving(JsonNode? oldFile, WizardSettings loaded)
    {
        using var temp = new TempFolder("v250");
        new SettingsStore(temp.Path).SaveLast(loaded);
        JsonNode? saved = JsonNode.Parse(File.ReadAllText(Path.Combine(temp.Path, "settings.json")));
        var lost = new List<string>();
        CollectLostValues("", oldFile, saved, lost);
        return lost;
    }

    private static JsonNode? ReadSample(string fileName)
    {
        JsonNode? sample = JsonNode.Parse(File.ReadAllText(SampleFile(fileName)));
        DropCapella(sample);
        return sample;
    }

    /// <summary>Capella was never readable: loading takes its ending out of every file type list, which is the one value that may go.</summary>
    private static void DropCapella(JsonNode? node)
    {
        if (node is not JsonObject values)
        {
            return;
        }

        foreach (var (name, value) in values)
        {
            if (name == "FileTypes" && value is JsonArray fileTypes)
            {
                fileTypes.Remove(fileTypes.FirstOrDefault(fileType => fileType!.GetValue<string>() == ".capx"));
                continue;
            }

            DropCapella(value);
        }
    }

    [Fact]
    public void SettingsSavedBy250_LoadWithEveryValueAndWithoutAMessage()
    {
        using var temp = new TempFolder("v250");
        File.Copy(SampleFile("settings.json"), Path.Combine(temp.Path, "settings.json"));

        WizardSettings loaded = new SettingsStore(temp.Path).LoadLast();

        Assert.Empty(ValuesLostBySaving(ReadSample("settings.json"), loaded));
        Assert.Equal(["settings.json"], Directory.GetFiles(temp.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void SettingsSavedBy250_GetTheDefaultsOfTheSettingsAddedLater()
    {
        using var temp = new TempFolder("v250");
        File.Copy(SampleFile("settings.json"), Path.Combine(temp.Path, "settings.json"));
        var defaults = new WizardSettings().Editor;

        var loaded = new SettingsStore(temp.Path).LoadLast().Editor;

        Assert.Equal(defaults.HideEmptyStaves, loaded.HideEmptyStaves);
        Assert.Equal(defaults.RollScaleFromGuess, loaded.RollScaleFromGuess);
        Assert.Empty(loaded.RollBendLimits);
        JsonObject oldEditor = ReadSample("settings.json")!["Editor"]!.AsObject();
        Assert.All(AddedAfter250, path => Assert.False(oldEditor.ContainsKey(path["/Editor/".Length..])));
    }

    [Fact]
    public void PresetsSavedBy250_LoadWithEveryValueAndWithoutAMessage()
    {
        using var temp = new TempFolder("v250");
        File.Copy(SampleFile("presets.json"), Path.Combine(temp.Path, "presets.json"));
        JsonObject oldPresets = ReadSample("presets.json")!.AsObject();

        var loaded = new SettingsStore(temp.Path).LoadUserPresets();

        Assert.Equal(oldPresets.Select(entry => entry.Key).Order(), loaded.Keys.Order());
        foreach (var (name, oldPreset) in oldPresets)
        {
            Assert.Empty(ValuesLostBySaving(oldPreset, loaded[name]));
        }

        Assert.Equal(["presets.json"], Directory.GetFiles(temp.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void SettingsAndPresetsThatNameCapella_LoadWithoutIt()
    {
        using var temp = new TempFolder("v250");
        File.Copy(SampleFile("settings.json"), Path.Combine(temp.Path, "settings.json"));
        File.Copy(SampleFile("presets.json"), Path.Combine(temp.Path, "presets.json"));
        var store = new SettingsStore(temp.Path);

        var loaded = store.LoadUserPresets().Values.Append(store.LoadLast()).ToList();

        Assert.Contains("\".capx\"", File.ReadAllText(SampleFile("settings.json")), StringComparison.Ordinal);
        Assert.All(loaded, settings => Assert.DoesNotContain(".capx", settings.Input.FileTypes));
        Assert.Equal(["presets.json", "settings.json"], Directory.GetFiles(temp.Path).Select(Path.GetFileName).Order());
    }

    [Theory]
    [InlineData("[null,\".capx\",\".gp\"]", new[] { ".gp" }, false)]
    [InlineData("[\".CAPX\"]", new string[0], true)]
    public void ASettingsFileWithAnEmptyEntryOrOnlyCapella_Loads_AndSaysWhenNoFileTypeIsLeft(string fileTypes, string[] expected, bool saysSo)
    {
        using var temp = new TempFolder("v250");
        JsonNode file = JsonNode.Parse(File.ReadAllText(SampleFile("settings.json")))!;
        file["Input"]!["FileTypes"] = JsonNode.Parse(fileTypes);
        string path = Path.Combine(temp.Path, "settings.json");
        File.WriteAllText(path, file.ToJsonString());

        WizardSettings? loaded = SettingsStore.LoadFile(path);

        Assert.Equal(expected, loaded!.Input.FileTypes);
        Assert.Equal(saysSo, SettingsValidator.Validate(loaded).Any(problem => problem.Message == "Choose at least one file type."));
    }

    [Fact]
    public void KeysSavedBy250_KeepWorking()
    {
        using var temp = new TempFolder("v250");
        File.Copy(SampleFile("settings.json"), Path.Combine(temp.Path, "settings.json"));
        File.Copy(SampleFile("presets.json"), Path.Combine(temp.Path, "presets.json"));
        var store = new SettingsStore(temp.Path);

        WizardSettings settings = store.LoadLast();
        WizardSettings preset = store.LoadUserPresets()["My walked preset"];

        Assert.Equal(["G/Em", "Bb/Gm"], settings.Input.KeyChoices.Select(choice => choice.Key));
        Assert.Equal("rock/song one.gp", settings.Input.KeyChoices[0].File);
        Assert.Equal("123-456", settings.Input.KeyChoices[0].Stamp);
        Assert.Equal("D/Bm", Assert.Single(preset.Input.KeyChoices).Key);
        Assert.All(settings.Input.KeyChoices.Concat(preset.Input.KeyChoices), choice => Assert.True(KeyNames.TryParse(choice.Key, out _)));
        Assert.Equal("E Minor", settings.Pitch.TargetKey);
        Assert.True(KeyNames.TryParse(settings.Pitch.TargetKey, out _));
    }

    [Fact]
    public void BuiltInPresetsSavedBy250_OpenAsTheCurrentPresetOfThatNameKeepingTheirValues()
    {
        JsonObject oldFiles = ReadSample("built-in-presets.json")!.AsObject();
        Assert.NotEmpty(oldFiles);

        foreach (var (oldName, oldFile) in oldFiles)
        {
            using var temp = new TempFolder("v250");
            File.WriteAllText(Path.Combine(temp.Path, "settings.json"), oldFile!.ToJsonString());

            WizardSettings loaded = new SettingsStore(temp.Path).LoadLast();

            string expectedName = BuiltInPresets.RenamedTo(oldName) ?? oldName;
            Assert.Equal(expectedName, loaded.PresetName);
            Assert.True(BuiltInPresets.Exists(loaded.PresetName), $"\"{oldName}\" opened as \"{loaded.PresetName}\", which is not a built-in preset.");
            oldFile["PresetName"] = expectedName;
            // The whole-song presets cut silent bars off before; these two switches change on purpose.
            if (BuiltInPresets.KeepsSilentEnds(expectedName))
            {
                oldFile["Split"]!["LeaveOutEmptyBars"] = false;
                oldFile["Split"]!["LeaveOutSilentParts"] = true;
            }

            // The presets with files per family wrote silent parts before; this switch changes on purpose.
            if (expectedName is BuiltInPresets.PrintableSheetsPerInstrumentPresetName or BuiltInPresets.FilesPerInstrumentPresetName)
            {
                oldFile["Split"]!["LeaveOutSilentParts"] = true;
            }

            Assert.Empty(ValuesLostBySaving(oldFile, loaded));
            Assert.Equal(["settings.json"], Directory.GetFiles(temp.Path).Select(Path.GetFileName));
        }
    }
}
