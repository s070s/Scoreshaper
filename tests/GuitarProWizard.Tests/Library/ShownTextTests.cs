using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Library;

/// <summary>Searches find words with and without accents, and lists stand in the order a person looks them up in.</summary>
public class ShownTextTests
{
    [Theory]
    [InlineData("Αγάπη", "αγαπη")]
    [InlineData("Αγάπη", "ΑΓΑΠΗ")]
    [InlineData("Café", "cafe")]
    [InlineData("Blue Song", "blue")]
    public void ASearch_NeedsNoAccents(string text, string search) => Assert.True(ShownText.Contains(text, search));

    [Fact]
    public void ASearch_StillMissesOtherWords() => Assert.False(ShownText.Contains("Café", "cake"));

    [Fact]
    public void Names_AreSortedWithAccentsAndNumbersAsAPersonReadsThem()
    {
        string[] names = ["10 - C", "Ωδή", "2 - B", "Ώρα", "1 - A", "Αγάπη"];

        Assert.Equal(["1 - A", "2 - B", "10 - C", "Αγάπη", "Ωδή", "Ώρα"], names.Order(ShownText.Order));
    }

    [Fact]
    public void TheCatalogue_SortsKeyFitAndTempoByTheirNumbers()
    {
        using var temp = new TempFolder("catalog-sort-values");
        var report = new FileReport { RelativePath = "01 Intro.gp", Facts = SongFacts.Read(TrackSongs.GuitarBassDrums()) };

        CatalogWriter.Write(temp.Path, [report]);

        string html = File.ReadAllText(Path.Combine(temp.Path, CatalogWriter.HtmlFileName));
        Assert.Contains("data-sort=\"120\"", html);
        Assert.Contains("numeric: true", html);
    }
}
