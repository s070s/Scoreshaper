using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class BendPresetStoreTests
{
    private const string FileName = "bend-presets.json";

    private static readonly BendSettings Vibrato = new(BendDirection.Both, 2, 50, BendShape.Sine, 480, 0, 20);

    [Fact]
    public void SaveRenameAndReload_SurviveANewStoreOnTheSameFolder_AndTheSettingsComeBackExactly()
    {
        using var folder = new TempFolder("bendpresets");
        var store = new BendPresetStore(folder.Path);

        Assert.Equal("", store.Save("Slow vibrato", Vibrato));
        Assert.Equal("", store.Save("Dive", new BendSettings(BendDirection.Down, 12, 1200, BendShape.Envelope, AttackPercent: 10, ReleasePercent: 70)));
        Assert.Equal("", store.Rename("Slow vibrato", "Vibrato 1/8"));

        var reopened = new BendPresetStore(folder.Path);
        Assert.Equal(["Dive", "Vibrato 1/8"], reopened.Names);
        Assert.Equal(Vibrato, reopened.Find("vibrato 1/8"));
        Assert.Equal(BendShape.Envelope, reopened.Find("Dive")!.Shape);
        Assert.Null(reopened.Find("Slow vibrato"));
        Assert.Contains("\"version\":1", File.ReadAllText(Path.Combine(folder.Path, FileName)));
    }

    [Fact]
    public void ASavedPresetIsAppliedAgainWithAChangedDepth_TheCurveFollowsTheNewDepthOnly()
    {
        using var folder = new TempFolder("bendpresets");
        var store = new BendPresetStore(folder.Path);
        store.Save("Vibrato", Vibrato);

        var deeper = store.Find("Vibrato")! with { DepthCents = 200 };

        var before = BendCurve.Points(Vibrato, 960);
        var after = BendCurve.Points(deeper, 960);
        Assert.Equal(before.Select(point => point.Tick), after.Select(point => point.Tick));
        Assert.Equal(before.Select(point => point.Value * 4), after.Select(point => point.Value));
        Assert.Equal(Vibrato, store.Find("Vibrato"));
    }

    [Fact]
    public void Save_ReplacesAPresetOfTheSameName_AndBadNamesAndBadSettingsAreRefused()
    {
        using var folder = new TempFolder("bendpresets");
        var store = new BendPresetStore(folder.Path);
        store.Save("A", Vibrato);

        Assert.Equal("", store.Save("a", Vibrato with { DepthCents = 80 }));
        Assert.Equal(80, store.Find("A")!.DepthCents);
        Assert.NotEqual("", store.Save("  ", Vibrato));
        Assert.Equal("The depth is 1 to 200 cents (the bend range is 2 semitones).", store.Save("B", Vibrato with { DepthCents = 300 }));
        Assert.NotEqual("", store.Rename("A", ""));
        Assert.Equal("There is no saved preset called Nope.", store.Rename("Nope", "B"));
        store.Save("B", Vibrato);
        Assert.Equal("A preset called b is already saved.", store.Rename("A", "b"));
        Assert.Equal(["A", "B"], store.Names);
    }

    [Fact]
    public void AFileThatCannotBeReadMeansNoPresets_AndAPresetOutOfRangeIsLeftOut()
    {
        using var folder = new TempFolder("bendpresets");
        string path = Path.Combine(folder.Path, FileName);
        File.WriteAllText(path, "{ not json");
        Assert.Empty(new BendPresetStore(folder.Path).Names);

        File.WriteAllText(path, "{\"version\":1,\"presets\":{\"Good\":{\"DepthCents\":50},\"Bad\":{\"DepthCents\":5000}}}");
        Assert.Equal(["Good"], new BendPresetStore(folder.Path).Names);
    }
}
