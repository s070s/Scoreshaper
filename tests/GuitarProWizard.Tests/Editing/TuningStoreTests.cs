using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public sealed class TuningStoreTests : IDisposable
{
    private static readonly int[] DropC = [36, 43, 48, 53, 57, 62];
    private static readonly int[] SevenString = [31, 36, 41, 46, 51, 55, 60];

    private readonly TempFolder folder = new("tuningstore");

    public void Dispose() => folder.Dispose();

    [Fact]
    public void Save_RoundTripsThroughTheFile_ANewStoreReadsTheSameTunings()
    {
        var store = new TuningStore(folder.Path);
        Assert.Equal("", store.Save("My drop", DropC));
        Assert.Equal("", store.Save("Seven", SevenString));

        var reopened = new TuningStore(folder.Path);

        Assert.Equal(["My drop", "Seven"], reopened.Names);
        Assert.Equal(DropC, reopened.Find("MY DROP")!);
        Assert.Equal(SevenString, reopened.Find("Seven")!);
    }

    [Fact]
    public void RenameAndDelete_KeepTheOtherTunings()
    {
        var store = new TuningStore(folder.Path);
        store.Save("A", DropC);
        store.Save("B", SevenString);
        store.Save("C", DropC);

        Assert.Equal("", store.Rename("A", "Z"));
        Assert.Equal("A tuning called c is already saved.", store.Rename("B", "c"));
        Assert.Equal("", store.Delete("B"));

        var reopened = new TuningStore(folder.Path);
        Assert.Equal(["C", "Z"], reopened.Names);
        Assert.Equal(DropC, reopened.Find("Z")!);
        Assert.Equal("There is no saved tuning called B.", reopened.Delete("B"));
    }

    [Fact]
    public void BuiltInTunings_CannotBeSavedOverRenamedOrDeleted_AndABadNameOrCountIsRefused()
    {
        var store = new TuningStore(folder.Path);

        Assert.Equal("drop d is a built-in tuning: it cannot be changed or deleted.", store.Delete("drop d"));
        Assert.Equal("DADGAD is a built-in tuning: it cannot be changed or deleted.", store.Save("DADGAD", DropC));
        Assert.Equal("Standard is a built-in tuning: it cannot be changed or deleted.", store.Rename("Standard", "Mine"));
        Assert.Equal("Give the tuning a name of 1 to 40 letters.", store.Save("  ", DropC));
        Assert.Equal("A tuning has 3 to 10 strings.", store.Save("Two", [40, 45]));
        Assert.Empty(store.Names);
    }

    [Fact]
    public void AFileThatCannotBeReadMeansNoTunings()
    {
        File.WriteAllText(Path.Combine(folder.Path, "tunings.json"), "not json");

        Assert.Empty(new TuningStore(folder.Path).Names);
    }

    // A1 E2 A2 D3 F#3 B3: a name the program has for seven strings, not for six.
    private static readonly int[] SixStringDropA = [33, 40, 45, 50, 54, 59];

    [Fact]
    public void ABuiltInNameOfAnotherNumberOfStrings_CanBeSavedKeptRenamedAndDeleted()
    {
        Assert.Equal("", new TuningStore(folder.Path).Save("Drop A", SixStringDropA));

        var reopened = new TuningStore(folder.Path);

        Assert.Equal(["Drop A"], reopened.Names);
        Assert.Equal("", reopened.Rename("Drop A", "Drop E"));
        Assert.Equal(["Drop E"], new TuningStore(folder.Path).Names);
        Assert.Equal("", reopened.Delete("Drop E"));
        Assert.Empty(reopened.Names);
        Assert.Equal("Drop A is a built-in tuning: it cannot be changed or deleted.", reopened.Save("Drop A", SevenString));
        Assert.Equal("Drop A is a built-in tuning: it cannot be changed or deleted.", reopened.Save("Drop A", [23, 28, 33, 38, 43, 48]));
    }
}
