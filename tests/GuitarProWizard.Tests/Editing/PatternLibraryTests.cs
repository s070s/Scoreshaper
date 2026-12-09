using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class PatternLibraryTests
{
    private static LibraryPattern Riff(string name = "Riff", string folder = "Riffs") => new(name, folder, PatternKinds.Notes, new Dictionary<string, string>(),
        new PatternNotes(3840, false, 2, "Major", [new PatternStep(0, 960, [50, 54]), new PatternStep(960, 480, [57], 100), new PatternStep(2880, 960, [62])]));

    private static LibraryPattern Settings(string kind, string name, string folder = "") =>
        new(name, folder, kind, new Dictionary<string, string> { ["rhythm"] = "D-DU-UDU", ["order"] = "6 5 4 3 2 1" });

    [Fact]
    public void SaveAndLoad_SurviveANewStore_NotesAndSettingsAndFoldersIncluded()
    {
        using var folder = new TempFolder("patternlib");
        var store = new PatternLibraryStore(folder.Path, false);

        Assert.Equal("", store.Save(Riff()));
        Assert.Equal("", store.Save(Settings(PatternKinds.Strum, "Folk strum", "Strums")));

        var reopened = new PatternLibraryStore(folder.Path, false);
        var riff = reopened.Find(PatternKinds.Notes, "RIFF")!;
        Assert.Equal("Riffs", riff.Folder);
        Assert.Equal(3840, riff.Notes!.LengthTicks);
        Assert.Equal([(0, 960, 50), (960, 480, 57), (2880, 960, 62)], riff.Notes.Steps.Select(step => (step.Start, step.Length, step.Pitches[0])));
        Assert.Equal([50, 54], riff.Notes.Steps[0].Pitches);
        Assert.Equal([null, 100, null], riff.Notes.Steps.Select(step => step.Velocity));
        Assert.Equal("D-DU-UDU", reopened.Find(PatternKinds.Strum, "folk strum")!.Settings["rhythm"]);
        Assert.Equal(["Riffs", "Strums"], reopened.Folders);
        Assert.Equal(["Riff"], reopened.Names(PatternKinds.Notes));
        Assert.Null(reopened.Find(PatternKinds.Arpeggio, "Riff"));
        Assert.Contains("\"version\":1", File.ReadAllText(Path.Combine(folder.Path, "pattern-library.json")));
    }

    [Fact]
    public void Save_ReplacesTheSameKindAndName_AndRefusesWhatIsNotGood()
    {
        using var folder = new TempFolder("patternlib");
        var store = new PatternLibraryStore(folder.Path, false);
        store.Save(Riff());

        Assert.Equal("", store.Save(Riff("riff", "Other")));
        Assert.Equal(["Other"], store.Folders);
        Assert.Single(store.All);

        Assert.NotEqual("", store.Save(Riff("  ")));
        Assert.NotEqual("", store.Save(Riff(new string('x', 41))));
        Assert.NotEqual("", store.Save(Riff("Built", LibraryPattern.BuiltInFolder)));
        Assert.NotEqual("", store.Save(Riff() with { Notes = null }));
        Assert.NotEqual("", store.Save(Settings(PatternKinds.Strum, "S") with { Notes = Riff().Notes }));
        Assert.NotEqual("", store.Save(Riff() with { Notes = Riff().Notes! with { Steps = [new PatternStep(0, 960, [200])] } }));
        Assert.NotEqual("", store.Save(Riff() with { Notes = Riff().Notes! with { Steps = [new PatternStep(480, 960, [50]), new PatternStep(0, 960, [52])] } }));
        Assert.NotEqual("", store.Save(Riff() with { Notes = Riff().Notes! with { Scale = "Nope" } }));
        Assert.Single(store.All);
    }

    [Fact]
    public void AFileThatCannotBeReadMeansNoPatterns_AndABadPatternInAGoodFileIsLeftOut()
    {
        using var folder = new TempFolder("patternlib");
        string path = Path.Combine(folder.Path, "pattern-library.json");
        File.WriteAllText(path, "{ not json");
        Assert.Empty(new PatternLibraryStore(folder.Path, false).All);

        File.WriteAllText(path, """{"version":1,"patterns":[{"name":"","folder":"","kind":"strum","settings":{}},{"name":"Ok","folder":"","kind":"strum","settings":{"a":"b"}},null,{"name":"Ok","folder":"X","kind":"strum","settings":{}}]}""");
        Assert.Equal(["Ok"], new PatternLibraryStore(folder.Path, false).Names(PatternKinds.Strum));

        File.WriteAllText(path, """{"version":2,"patterns":[]}""");
        Assert.Empty(new PatternLibraryStore(folder.Path, false).All);
    }

    [Fact]
    public void Search_FindsByNameOrFolder_AndRenameMoveAndDeleteKeepTheOthers()
    {
        using var folder = new TempFolder("patternlib");
        var store = new PatternLibraryStore(folder.Path, false);
        store.Save(Riff("Blues riff", "Riffs"));
        store.Save(Riff("Walk", "Bass"));
        store.Save(Settings(PatternKinds.Strum, "Blues strum", "Strums"));

        Assert.Equal(["Walk"], store.Search("WAL").Select(pattern => pattern.Name));
        Assert.Equal(["Blues riff"], store.Search("riffs").Select(pattern => pattern.Name));
        Assert.Equal(["Blues riff", "Blues strum"], store.Search("blues").Select(pattern => pattern.Name));
        Assert.Equal(["Blues strum"], store.Search("blues", PatternKinds.Strum).Select(pattern => pattern.Name));
        Assert.Equal(3, store.Search("").Count);
        Assert.Empty(store.Search("zzz"));

        Assert.Equal("", store.Rename(PatternKinds.Notes, "walk", "Walking bass"));
        Assert.Equal("", store.Move(PatternKinds.Notes, "Blues riff", ""));
        Assert.Equal("", store.Delete(PatternKinds.Strum, "Blues strum"));

        var reopened = new PatternLibraryStore(folder.Path, false);
        Assert.Equal(["Blues riff", "Walking bass"], reopened.Names(PatternKinds.Notes));
        Assert.Equal("", reopened.Find(PatternKinds.Notes, "Blues riff")!.Folder);
        Assert.Equal(3840, reopened.Find(PatternKinds.Notes, "Walking bass")!.Notes!.LengthTicks);
        Assert.Null(reopened.Find(PatternKinds.Strum, "Blues strum"));
        Assert.Equal(["Bass"], reopened.Folders);
    }

    [Fact]
    public void RenameMoveAndDelete_RefuseWhatCannotWork_AndChangeNothing()
    {
        using var folder = new TempFolder("patternlib");
        var store = new PatternLibraryStore(folder.Path, false);
        store.Save(Riff("A"));
        store.Save(Riff("B"));

        Assert.NotEqual("", store.Rename(PatternKinds.Notes, "A", "b"));
        Assert.NotEqual("", store.Rename(PatternKinds.Notes, "A", " "));
        Assert.NotEqual("", store.Rename(PatternKinds.Notes, "Nope", "C"));
        Assert.NotEqual("", store.Move(PatternKinds.Notes, "A", LibraryPattern.BuiltInFolder));
        Assert.NotEqual("", store.Move(PatternKinds.Notes, "Nope", "X"));
        Assert.NotEqual("", store.Delete(PatternKinds.Strum, "A"));
        Assert.Equal("", store.Rename(PatternKinds.Notes, "A", "a"));
        Assert.Equal(["a", "B"], store.Names(PatternKinds.Notes));
        Assert.Equal(["Riffs"], store.Folders);
    }

    [Fact]
    public void BuiltInPatterns_AreListedAndFoundWithTheSavedOnes_ButNeverSavedChangedOrDeleted()
    {
        using var folder = new TempFolder("patternlib");
        var store = new PatternLibraryStore(folder.Path);
        store.Save(Riff());

        Assert.Contains("Rock beat", store.Names(PatternKinds.Notes));
        Assert.Contains("Riff", store.Names(PatternKinds.Notes));
        Assert.Contains(LibraryPattern.BuiltInFolder, store.Folders);
        Assert.True(store.Find(PatternKinds.Strum, "folk strum")!.IsBuiltIn);
        Assert.Equal(["Rock beat"], store.Search("rock", PatternKinds.Notes).Select(pattern => pattern.Name));
        Assert.NotEqual("", store.Rename(PatternKinds.Notes, "Rock beat", "Mine"));
        Assert.NotEqual("", store.Move(PatternKinds.Notes, "Rock beat", "Mine"));
        Assert.NotEqual("", store.Delete(PatternKinds.Notes, "Rock beat"));
        Assert.NotEqual("", store.Save(Riff("rock beat")));
        Assert.NotEqual("", store.Rename(PatternKinds.Notes, "Riff", "Rock beat"));

        string file = File.ReadAllText(Path.Combine(folder.Path, "pattern-library.json"));
        Assert.DoesNotContain("Rock beat", file, StringComparison.Ordinal);
        Assert.Contains("Riff", file, StringComparison.Ordinal);
    }
}
