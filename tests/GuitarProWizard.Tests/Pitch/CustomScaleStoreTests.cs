using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Pitch;

/// <summary>"My scales" lives in one static place while the program runs; the tests that set it run one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class CustomScaleCollection
{
    public const string Name = "customScales";
}

[Collection(CustomScaleCollection.Name)]
public sealed class CustomScaleStoreTests : IDisposable
{
    private static readonly int MinorPentatonicMask = CustomScaleStore.MaskOf([0, 3, 5, 7, 10]);

    private readonly TempFolder folder = new("customscales");

    public void Dispose()
    {
        ScaleCatalog.UseCustomScales(null);
        folder.Dispose();
    }

    [Fact]
    public void Save_KeepsTheScaleInTheFile_AndANewStoreReadsIt()
    {
        var store = new CustomScaleStore(folder.Path);

        Assert.Equal("", store.Save("  My Penta ", MinorPentatonicMask));

        var reread = new CustomScaleStore(folder.Path);
        Assert.Equal(["My Penta"], reread.Names);
        Assert.Equal([0, 3, 5, 7, 10], reread.Find("my penta")!.Intervals);
        Assert.Equal("My Penta", reread.Find("MY PENTA")!.Name);
        Assert.Contains("\"My Penta\":\"0 3 5 7 10\"", File.ReadAllText(Path.Combine(folder.Path, "custom-scales.json")));
    }

    [Theory]
    [InlineData("", "Give the scale a name of 1 to 40 letters.")]
    [InlineData("Dorian", "Dorian is already a name in the scale lists: choose another name.")]
    [InlineData("song key", "song key is already a name in the scale lists: choose another name.")]
    [InlineData("Custom", "Custom is already a name in the scale lists: choose another name.")]
    public void Save_RefusesANameTheListsAlreadyUse(string name, string sentence)
    {
        Assert.Equal(sentence, new CustomScaleStore(folder.Path).Save(name, MinorPentatonicMask));
    }

    [Theory]
    [InlineData(new[] { 2, 4, 7 })]
    [InlineData(new[] { 0 })]
    public void Save_RefusesNotesWithoutTheRootOrWithOnlyTheRoot(int[] notes)
    {
        var store = new CustomScaleStore(folder.Path);

        Assert.Equal("A scale needs its root and at least one other note.", store.Save("Odd", CustomScaleStore.MaskOf(notes)));
        Assert.Empty(store.Names);
    }

    [Fact]
    public void RenameAndDelete_WorkOnSavedScalesAndSayWhyNot()
    {
        var store = new CustomScaleStore(folder.Path);
        store.Save("One", MinorPentatonicMask);
        store.Save("Two", CustomScaleStore.MaskOf([0, 4, 7]));

        Assert.Equal("A scale called Two is already saved.", store.Rename("One", "Two"));
        Assert.Equal("", store.Rename("One", "Three"));
        Assert.Equal("There is no saved scale called One.", store.Delete("One"));
        Assert.Equal("", store.Delete("Two"));
        Assert.Equal(["Three"], new CustomScaleStore(folder.Path).Names);
    }

    [Fact]
    public void AFileThatCannotBeRead_MeansNoSavedScales()
    {
        File.WriteAllText(Path.Combine(folder.Path, "custom-scales.json"), "{ not json");

        Assert.Empty(new CustomScaleStore(folder.Path).Names);
    }

    [Fact]
    public void SavedScales_AreListedAfterTheBuiltInOnes_AndToolsUseThem()
    {
        var store = new CustomScaleStore(folder.Path);
        ScaleCatalog.UseCustomScales(store);
        var tool = EditorTools.Registry.ForAction(EditorAction.TransposeDiatonically)!;
        var scaleChoices = tool.Fields.First(field => field.Key == "scale").Choices!;
        Assert.Equal(44, scaleChoices.Count);

        store.Save("My Penta", MinorPentatonicMask);

        Assert.Equal(["My Penta", "Custom"], scaleChoices.TakeLast(2));
        Assert.Equal("My Penta", PaneHighlight.ScaleChoices[^1]);
        Assert.Equal(MinorPentatonicMask, ScaleCatalog.Find("my penta")!.Mask);
        Assert.Equal("", tool.Fields.First(field => field.Key == "scale").Problem("My Penta"));
    }

    [Fact]
    public void ARenameWithChangedTicks_SaysThatTheyAreNotSaved()
    {
        var store = new CustomScaleStore(folder.Path);
        Assert.Equal("", store.Save("Mine", MinorPentatonicMask));
        int oneMore = MinorPentatonicMask | CustomScaleStore.MaskOf([2]);
        Assert.Equal("", store.Rename("Mine", "Other"));

        Assert.Equal("Renamed. The changed notes are not saved yet: press Save.", store.UnsavedNotesSentence("Other", oneMore));
        Assert.Equal("", store.UnsavedNotesSentence("Other", MinorPentatonicMask));
    }

    [Fact]
    public void TheMyScalesWindow_TicksTheChangedNotesAgainAfterARename()
    {
        string window = AppSource.File("MyScalesWindow.xaml.cs");

        Assert.Contains("int ticked = TickedMask;\n        Report(result, newName);", window, StringComparison.Ordinal);
        Assert.Contains("TickNotes(ticked);", window, StringComparison.Ordinal);
    }

    [Fact]
    public void SelectedNotes_IsRefused_AndAScaleSavedUnderItBeforeIsKeptAsSaved()
    {
        Assert.Equal(
            "Selected notes is already a name in the scale lists: choose another name.",
            new CustomScaleStore(folder.Path).Save("Selected notes", MinorPentatonicMask));
        File.WriteAllText(Path.Combine(folder.Path, "custom-scales.json"), """{"version":1,"scales":{"Selected notes":"0 3 5 7 10"}}""");

        var store = new CustomScaleStore(folder.Path);

        Assert.Equal(["Selected notes (saved)"], store.Names);
        Assert.Equal([0, 3, 5, 7, 10], store.Find("Selected notes (saved)")!.Intervals);
    }
}
