using System.Text.Json.Nodes;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Pitch;

/// <summary>A list file that was put together by hand: two names that differ only in capitals are both kept, and an entry of nothing is left out.</summary>
public sealed class NamedListSpellingTests : IDisposable
{
    private readonly TempFolder folder = new("spellings");

    public void Dispose() => folder.Dispose();

    /// <summary>Saves "Mine", then writes the same entry again as "mine" and an empty one as "Gone", and reads the list again.</summary>
    private List<string> NamesAfterAHandMadeJoin(string fileName, string listName, Action save, Func<IReadOnlyList<string>> read)
    {
        save();
        string path = Path.Combine(folder.Path, fileName);
        var root = JsonNode.Parse(File.ReadAllText(path))!;
        var list = root[listName]!.AsObject();
        list["mine"] = list["Mine"]!.DeepClone();
        list["Gone"] = null;
        File.WriteAllText(path, root.ToJsonString());
        return [.. read()];
    }

    [Theory]
    [InlineData("scales")]
    [InlineData("tunings")]
    [InlineData("kits")]
    [InlineData("presets")]
    [InlineData("tables")]
    [InlineData("keyswitches")]
    public void BothSpellingsStay_AndTheEmptyEntryGoes(string kind)
    {
        var names = kind switch
        {
            "scales" => NamesAfterAHandMadeJoin("custom-scales.json", "scales",
                () => new CustomScaleStore(folder.Path).Save("Mine", CustomScaleStore.MaskOf([0, 3, 7])), () => new CustomScaleStore(folder.Path).Names),
            "tunings" => NamesAfterAHandMadeJoin("tunings.json", "tunings",
                () => new TuningStore(folder.Path).Save("Mine", [36, 43, 48, 53, 57, 62]), () => new TuningStore(folder.Path).Names),
            "kits" => NamesAfterAHandMadeJoin("kits.json", "kits",
                () => new KitStore(folder.Path).Save("Mine", [new KitPiece("Kick", 36, 9, KitHead.Normal)]), () => new KitStore(folder.Path).Names),
            "presets" => NamesAfterAHandMadeJoin("bend-presets.json", "presets",
                () => new BendPresetStore(folder.Path).Save("Mine", new BendSettings(BendDirection.Both, 2, 50, BendShape.Sine, 480, 0, 20)),
                () => new BendPresetStore(folder.Path).Names),
            "tables" => NamesAfterAHandMadeJoin("remap-tables.json", "tables",
                () => new RemapTableStore(folder.Path).Save("Mine", "E>D"), () => new RemapTableStore(folder.Path).Names),
            _ => NamesAfterAHandMadeJoin("keyswitch-maps.json", "maps", SaveMap, () => new KeyswitchMapStore(folder.Path).Names),
        };

        Assert.Equal(["Mine", "mine 2"], names);
    }

    private void SaveMap()
    {
        Assert.True(KeyswitchMap.TryParse("Palm mute=C1", 11, out var map, out _));
        new KeyswitchMapStore(folder.Path).Save("Mine", map);
    }

    [Fact]
    public void ANumberedName_StaysShortEnoughToBeReadAgain()
    {
        var entries = new SortedDictionary<string, int>(StringComparer.OrdinalIgnoreCase) { [new string('a', 40)] = 1 };

        entries.AddUnderFreeName(new string('A', 40), 2, 40);

        Assert.Equal(new string('A', 38) + " 2", entries.Keys.Single(name => name.EndsWith('2')));
    }
}
