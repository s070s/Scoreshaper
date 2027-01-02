using System.Text;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Tuning and capo lines of a text tab, rows too long for a bar, and the other endings of text tabs.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class TextTabSettingLineTests
{
    private const string Lettered = "e|-0-----------|\nB|-------------|\nG|-------------|\nD|-------------|\nA|-------------|\nE|-3-----------|\n";
    private const string Unlettered = "|-0-----------|\n|-------------|\n|-------------|\n|-------------|\n|-------------|\n|-3-----------|\n";
    private const string DropD = "e|-0-----------|\nB|-------------|\nG|-------------|\nD|-------------|\nA|-------------|\nD|-3-----------|\n";

    /// <summary>The notice of the Editor after it opened the text as a file.</summary>
    private static string Notice(string text, string ending = ".txt")
    {
        using var folder = new TempFolder("tabline");
        string path = Path.Combine(folder.Path, "song" + ending);
        File.WriteAllText(path, text);
        var opened = EditorSongs.Open(path, folder.Path, folder.Path);
        return opened.Song?.Notice ?? opened.Message;
    }

    private static string Unused(string line) => $"The line \"{line}\" was not used: set the tuning and the capo in the Track menu, with Keep the frets.";

    [Theory]
    [InlineData("Tuning: Eb Ab Db Gb Bb Eb", Lettered, "Tuning: Eb Ab Db Gb Bb Eb")]
    [InlineData("Capo 2", Lettered, "Capo 2")]
    [InlineData("Tuned half a step down", Unlettered, "Tuned half a step down")]
    [InlineData("Tuning: E A D G B E, Capo 2", Lettered, "Tuning: E A D G B E, Capo 2")]
    [InlineData("Tuning: E A D G B E\nCapo 2", Lettered, "Capo 2")]
    [InlineData("Tuning: Drop D", Unlettered, "Tuning: Drop D")]
    [InlineData("Capo on the 3rd fret, as the singer on the record had it, so the chords fit her voice", Lettered,
        "Capo on the 3rd fret, as the singer on the record had it, so")]
    public void ATuningOrCapoLine_IsNamed(string top, string tab, string named)
    {
        Assert.Contains(Unused(named), Notice(top + "\n\n" + tab));
    }

    [Theory]
    [InlineData("Standard tuning", Lettered)]
    [InlineData("Capo: none", Lettered)]
    [InlineData("No capo", Lettered)]
    [InlineData("Tuning: E A D G B E", Lettered)]
    [InlineData("Tuning: EADGBE", Unlettered)]
    [InlineData("Tuning: Drop D", DropD)]
    [InlineData("My song", Lettered)]
    public void ALineWithoutSomethingLeftToSet_IsOnlyCounted(string top, string tab)
    {
        string notice = Notice(top + "\n\n" + tab);

        Assert.DoesNotContain("was not used", notice);
        Assert.Contains("1 other line of the text was ignored.", notice);
    }

    [Fact]
    public void ANamedLine_IsStillCounted()
    {
        Assert.Contains("1 other line of the text was ignored.", Notice("Capo 2\n\n" + Lettered));
    }

    private static TextTabResult ReadRow(int columns)
    {
        string first = "e|-5" + new string('-', columns - 2) + "|\n";
        string other = "B|" + new string('-', columns) + "|\n";
        return TextTabReader.Read(Encoding.UTF8.GetBytes(first + string.Concat(Enumerable.Repeat(other, 5))), "Row");
    }

    [Fact]
    public void ARowTooLongForABar_SaysToPutBarLines()
    {
        var result = ReadRow(100);

        Assert.Null(result.Score);
        Assert.Equal("The bars of this tab are too long (33 eighths). Put bar lines | into the rows. Nothing was opened.", result.Message);
    }

    [Theory]
    [InlineData(97)]
    [InlineData(103)]
    public void ARowThatFitsABar_Opens(int columns)
    {
        Assert.NotNull(ReadRow(columns).Score);
    }

    [Theory]
    [InlineData(".tab")]
    [InlineData(".TAB")]
    [InlineData(".btab")]
    [InlineData(".crd")]
    public void TheOtherEndings_OpenAsATextTab(string ending)
    {
        Assert.True(TextTabReader.HasTextEnding("song" + ending));
        Assert.Equal(Notice(Lettered), Notice(Lettered, ending));
    }

    [Fact]
    public void ATabFileOfRandomBytes_OpensNothing()
    {
        byte[] bytes = new byte[400];
        new Random(1).NextBytes(bytes);
        using var folder = new TempFolder("tabrandom");
        string path = Path.Combine(folder.Path, "song.tab");
        File.WriteAllBytes(path, bytes);

        var opened = EditorSongs.Open(path, folder.Path, folder.Path);

        Assert.Null(opened.Song);
        Assert.Equal($"song.tab: {TextTabReader.NoTab}", opened.Message);
    }

    [Fact]
    public void TheWindowOfOpenSong_ListsTheOtherEndings()
    {
        Assert.Contains("TextTabReader.Endings", AppSource.Method(AppSource.File("Dialogs.cs"), "public static string? PickSongFile"));
    }
}
