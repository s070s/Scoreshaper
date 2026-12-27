using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Pitch;

namespace GuitarProWizard.Tests.Editing;

/// <summary>SS-QB13-C03-C01: saving a name again with other capitals keeps the typed spelling.</summary>
[Collection(CustomScaleCollection.Name)]
public sealed class StoreSpellingTests : IDisposable
{
    public void Dispose() => ScaleCatalog.UseCustomScales(null);

    [Fact]
    public void Tunings_TakeTheTypedSpelling()
    {
        using var folder = new TempFolder("spelling");
        var store = new TuningStore(folder.Path);
        int[] pitches = [38, 45, 50, 55, 59, 64];
        store.Save("Riff", pitches);

        Assert.Equal("", store.Save("riff", pitches));

        Assert.Equal(["riff"], new TuningStore(folder.Path).Names);
    }

    [Fact]
    public void ThePane_KeepsAScaleRenamedInItsCapitals_AndDropsADeletedOne()
    {
        using var folder = new TempFolder("spelling");
        var store = new CustomScaleStore(folder.Path);
        ScaleCatalog.UseCustomScales(store);
        store.Save("blues in e", CustomScaleStore.MaskOf([0, 3, 5, 6, 7, 10]));
        Assert.Equal("", store.Rename("blues in e", "Blues in E"));

        Assert.Equal("Blues in E", PaneHighlight.StillListed("blues in e"));
        Assert.Equal(PaneHighlight.SongKey, PaneHighlight.StillListed(PaneHighlight.SongKey));
        store.Delete("Blues in E");
        Assert.Equal(PaneHighlight.SongKey, PaneHighlight.StillListed("Blues in E"));
    }

    [Fact]
    public void OwnScales_TakeTheTypedSpelling()
    {
        using var folder = new TempFolder("spelling");
        var store = new CustomScaleStore(folder.Path);
        int mask = CustomScaleStore.MaskOf([0, 3, 7]);
        store.Save("Riff", mask);

        Assert.Equal("", store.Save("riff", mask));

        Assert.Equal(["riff"], new CustomScaleStore(folder.Path).Names);
    }

    [Fact]
    public void BendPresets_TakeTheTypedSpelling()
    {
        using var folder = new TempFolder("spelling");
        var store = new BendPresetStore(folder.Path);
        var settings = new BendSettings(BendDirection.Down, 12, 1200, BendShape.Envelope, AttackPercent: 10, ReleasePercent: 70);
        store.Save("Riff", settings);

        Assert.Equal("", store.Save("riff", settings));

        Assert.Equal(["riff"], new BendPresetStore(folder.Path).Names);
    }

    [Fact]
    public void RemapTables_TakeTheTypedSpelling()
    {
        using var folder = new TempFolder("spelling");
        var store = new RemapTableStore(folder.Path);
        store.Save("Riff", "D>G");

        Assert.Equal("", store.Save("riff", "D>A"));

        Assert.Equal(["riff"], new RemapTableStore(folder.Path).Names);
    }

    [Fact]
    public void KeyswitchMaps_TakeTheTypedSpelling()
    {
        using var folder = new TempFolder("spelling");
        var store = new KeyswitchMapStore(folder.Path);
        store.Save("Riff", KeyswitchTests.Map("Slide=E1"));

        Assert.Equal("", store.Save("riff", KeyswitchTests.Map("Bend=F1")));

        Assert.Equal(["riff"], new KeyswitchMapStore(folder.Path).Names);
    }

    [Fact]
    public void Kits_TakeTheTypedSpelling()
    {
        using var folder = new TempFolder("spelling");
        var store = new KitStore(folder.Path);
        List<KitPiece> pieces = [new KitPiece("Kick", 35, 9, KitHead.Normal)];
        store.Save("Riff", pieces);

        Assert.Equal("", store.Save("riff", pieces));

        Assert.Equal(["riff"], new KitStore(folder.Path).Names);
    }
}
