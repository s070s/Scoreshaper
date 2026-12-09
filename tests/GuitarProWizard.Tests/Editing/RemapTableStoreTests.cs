using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class RemapTableStoreTests
{
    [Fact]
    public void SaveRenameAndLoad_SurviveANewStoreOnTheSameFolder()
    {
        using var folder = new TempFolder("remaptables");
        var store = new RemapTableStore(folder.Path);

        Assert.Equal("", store.Save("Drop D", "E>D, E2>D2"));
        Assert.Equal("", store.Save("Bass line", "M3>P4"));
        Assert.Equal("", store.Rename("Drop D", "Drop D guitar"));

        var reopened = new RemapTableStore(folder.Path);
        Assert.Equal(["Bass line", "Drop D guitar"], reopened.Names);
        Assert.Equal("E>D, E2>D2", reopened.Find("drop d guitar"));
        Assert.Null(reopened.Find("Drop D"));
        Assert.Contains("\"version\":1", File.ReadAllText(Path.Combine(folder.Path, "remap-tables.json")));
    }

    [Fact]
    public void Save_ReplacesATableOfTheSameName_AndBadNamesAreRefused()
    {
        using var folder = new TempFolder("remaptables");
        var store = new RemapTableStore(folder.Path);
        store.Save("A", "D>G");

        Assert.Equal("", store.Save("a", "D>A"));
        Assert.Equal("D>A", store.Find("A"));
        Assert.NotEqual("", store.Save("  ", "D>G"));
        Assert.NotEqual("", store.Rename("A", ""));
        Assert.NotEqual("", store.Rename("Nope", "B"));
        store.Save("B", "G>A");
        Assert.NotEqual("", store.Rename("A", "b"));
        Assert.Equal(["A", "B"], store.Names);
    }

    [Fact]
    public void AFileThatCannotBeReadMeansNoTables()
    {
        using var folder = new TempFolder("remaptables");
        File.WriteAllText(Path.Combine(folder.Path, "remap-tables.json"), "{ not json");

        Assert.Empty(new RemapTableStore(folder.Path).Names);
    }
}
