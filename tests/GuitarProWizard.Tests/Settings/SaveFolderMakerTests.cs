using GuitarProWizard.Core.Settings;

// Not namespace ...Tests.Settings: that name would hide the "Settings" variables of the other tests.
namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>Process makes the save folder first; a place that cannot be written to stops it with one sentence.</summary>
public sealed class SaveFolderMakerTests : IDisposable
{
    private readonly TempFolder temp = new("savefoldermaker");

    public void Dispose() => temp.Dispose();

    [Fact]
    public void TryCreate_MakesAFolderThatIsNotThereYet()
    {
        string folder = Path.Combine(temp.Path, "songs - ScoreShaper");

        string problem = SaveFolderMaker.TryCreate(folder);

        Assert.Equal("", problem);
        Assert.True(Directory.Exists(folder));
    }

    [Fact]
    public void TryCreate_AFolderThatRefusesAFile_GivesTheSentence()
    {
        string problem = SaveFolderMaker.TryCreate(temp.Path, _ => throw new UnauthorizedAccessException());

        Assert.Equal(SaveFolderMaker.CannotWriteText, problem);
    }

    [Fact]
    public void TryCreate_TheTestFileIsGoneAgain()
    {
        Assert.Equal("", SaveFolderMaker.TryCreate(temp.Path));

        Assert.Empty(Directory.GetFileSystemEntries(temp.Path));
    }

    [Fact]
    public void TryCreate_AcceptsAFolderThatExists()
    {
        Assert.Equal("", SaveFolderMaker.TryCreate(temp.Path));
    }

    [Fact]
    public void TryCreate_ADeepNewFolderIsMadeWithItsParents()
    {
        string folder = Path.Combine(temp.Path, "a", "b", "results");

        Assert.Equal("", SaveFolderMaker.TryCreate(folder));
        Assert.True(Directory.Exists(folder));
    }

    [Fact]
    public void TryCreate_AFileInTheWayGivesTheSentence()
    {
        string file = Path.Combine(temp.Path, "notes.txt");
        File.WriteAllText(file, "x");

        string problem = SaveFolderMaker.TryCreate(Path.Combine(file, "results"));

        Assert.Equal(SaveFolderMaker.CannotMakeText, problem);
    }

    [Fact]
    public void TryCreate_ANameWithForbiddenCharactersGivesTheSentence()
    {
        Assert.Equal(SaveFolderMaker.CannotMakeText, SaveFolderMaker.TryCreate(Path.Combine(temp.Path, "bad|name")));
    }
}
