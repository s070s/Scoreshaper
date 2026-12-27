using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Word search in the files panel and in Add track, the search boxes that find nothing, and the names of two songs in Compare.</summary>
public class SearchAndNamesTests
{
    private static readonly string[] Files = [@"C:\s\Rammstein - Engel.gp", @"C:\s\Rammstein - Sonne 12.gp", @"C:\s\Engel.gp"];

    [Fact]
    public void TheFilesPanel_FindsEveryWord_AlsoApart()
    {
        Assert.Equal([Files[0]], EditorFiles.Filter(Files, "rammstein engel"));
        Assert.Equal([Files[0], Files[2]], EditorFiles.Filter(Files, "engel"));
        Assert.Equal([Files[1]], EditorFiles.Filter(Files, "12"));
        Assert.Equal(Files, EditorFiles.Filter(Files, " "));
        Assert.Empty(EditorFiles.Filter(Files, "rammstein mutter"));
    }

    [Fact]
    public void AddTrack_FindsEveryWordOfASoundsName()
    {
        var found = AddTrackChoices.Matching(withDrums: false, "guitar steel");

        Assert.Contains(found, line => line.Name.Contains("steel", StringComparison.OrdinalIgnoreCase));
        Assert.All(found, line => Assert.Contains("guitar", line.Name, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TheKeyList_SaysWhenNoActionFits()
    {
        var bindings = new EditorKeyBindings([]);

        Assert.Equal("No action matches.", bindings.MessageFor(bindings.Rows("vibratto")));
        Assert.Equal("", bindings.MessageFor(bindings.Rows("")));
        Assert.Equal("", bindings.MessageFor(bindings.Rows("rest")));
        Assert.Contains("Message = Bindings.MessageFor(rows);", AppSource.File("ViewModels", "EditorKeysViewModel.cs"));
    }

    [Fact]
    public void TheScaleFind_SaysWhenNoScaleFits()
    {
        string[] names = ["Off", "Major", "Dorian"];

        Assert.Equal("No scale matches.", ScaleText.NoMatchLine(names, "spanish"));
        Assert.Equal("", ScaleText.NoMatchLine(names, "  "));
        Assert.Equal("", ScaleText.NoMatchLine(names, "dor"));
        Assert.Contains("Text=\"{Binding ScaleFindLine}\"", AppSource.File("EditorView.xaml"));
    }

    [Theory]
    [InlineData(@"C:\a\Band\Song.gp", @"C:\a\Tom\Song 2.gp", "Song.gp", "Song 2.gp")]
    [InlineData(@"C:\a\Band\Song.gp", @"C:\a\From Tom\song.gp", "Song.gp (Band)", "song.gp (From Tom)")]
    [InlineData(@"C:\a\Band\Song.gp", @"D:\b\band\Song.gp", @"Song.gp (C:\a\Band)", @"Song.gp (D:\b\band)")]
    public void TwoSongsOfOneFileName_AreToldApartByTheirFolders(string first, string second, string firstName, string secondName) =>
        Assert.Equal((firstName, secondName), SongCompare.NamesOf(first, second));

    [Fact]
    public void TheCompareWindow_TakesTheNamesFromTheRule() =>
        Assert.Contains("var (firstName, secondName) = SongCompare.NamesOf(firstPath, secondPath);", AppSource.File("ViewModels", "EditorViewModel.Compare.cs"));
}
