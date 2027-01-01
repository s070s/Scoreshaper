using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The folder of the Export window may be pasted with Explorer's Copy as path, quotation marks included.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class ExportFolderTests
{
    [Theory]
    [InlineData("")]
    [InlineData("\"")]
    public void AnExport_TakesTheFolderWithAndWithoutQuotationMarks(string quote)
    {
        using var folder = new TempFolder("export-quoted");
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Lead\" :4 2.6 3.6 3.6 3.6 |");
        var request = new ExportRequest(ExportFormat.GuitarPro, quote + folder.Path + quote, "Song", [null]);

        var result = EditorExport.Run(score, [], request, new SheetSettings(), new SongSaver(isDemo: false));

        Assert.Equal("", result.Problem);
        Assert.Single(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public void TheExportWindow_CleansItsFolderBox() =>
        Assert.Contains("public string Folder => FolderPaths.Clean(FolderBox.Text);", AppSource.File("ExportWindow.xaml.cs"));
}
