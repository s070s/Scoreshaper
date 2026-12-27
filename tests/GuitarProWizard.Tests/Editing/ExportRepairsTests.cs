using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The line about the songs folder in Export, and the dots per inch of a PNG picture.</summary>
public class ExportRepairsTests
{
    private const string Songs = @"C:\Songs";
    private const string Saved = @"C:\Songs\Saved";

    private static string LineFor(ExportFormat format, string folder, InputSettings? input = null) =>
        EditorExport.SongsFolderLine(format, folder, (Songs, Saved), input ?? new InputSettings());

    [Theory]
    [InlineData(ExportFormat.GuitarPro, Songs)]
    [InlineData(ExportFormat.Midi, @"C:\songs\")]
    [InlineData(ExportFormat.GuitarPro, @"C:\Songs\Band")]
    public void AFileARunWouldRead_IsSaidToBeASong(ExportFormat format, string folder) =>
        Assert.Equal("This is your songs folder: Process reads these files as songs too.", LineFor(format, folder));

    [Theory]
    [InlineData(ExportFormat.Pdf, Songs)]
    [InlineData(ExportFormat.Png, Songs)]
    [InlineData(ExportFormat.GuitarPro, @"C:\Other")]
    [InlineData(ExportFormat.GuitarPro, Saved)]
    [InlineData(ExportFormat.GuitarPro, @"C:\Songs\Saved\Parts")]
    [InlineData(ExportFormat.GuitarPro, "")]
    public void AnyOtherFile_HasNoLine(ExportFormat format, string folder) => Assert.Equal("", LineFor(format, folder));

    [Fact]
    public void ASubfolderThatIsNotRead_AndAFileTypeThatIsNotTicked_HaveNoLine()
    {
        var topOnly = new InputSettings { IncludeSubfolders = false };
        var noGuitarPro = new InputSettings { FileTypes = [".mid"] };

        Assert.Equal("", LineFor(ExportFormat.GuitarPro, @"C:\Songs\Band", topOnly));
        Assert.Equal(EditorExport.SongsFolderSentence, LineFor(ExportFormat.GuitarPro, Songs, topOnly));
        Assert.Equal("", LineFor(ExportFormat.GuitarPro, Songs, noGuitarPro));
    }

    [Fact]
    public void TheExportWindow_ShowsTheLineUnderTheFolder()
    {
        string code = AppSource.File("ExportWindow.xaml.cs");

        Assert.Contains("x:Name=\"SongsFolderText\"", AppSource.File("ExportWindow.xaml"));
        Assert.Contains("FolderBox.TextChanged += (sender, eventArgs) => ShowSongsFolderLine();", code);
        Assert.Contains("EditorExport.SongsFolderLine(format, target, folders(), SongsFolderInput())", AppSource.File("ViewModels", "EditorViewModel.Export.cs"));
        Assert.Contains("Editor.SongsFolderInput = () => Settings.CurrentSettings.Input;", AppSource.File("ViewModels", "MainViewModel.cs"));
    }

    private static byte[] Picture()
    {
        using var surface = SKSurface.Create(new SKImageInfo(7, 5));
        surface.Canvas.Clear(SKColors.White);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    // The bytes of the size block as other programs write it for these two numbers, check number included.
    [Theory]
    [InlineData(72, "00000009-70485973-00000B13-00000B13-01-009A9C18")]
    [InlineData(300, "00000009-70485973-00002E23-00002E23-01-78A53F76")]
    public void APicture_HoldsItsDotsPerInch_AndIsReadAsBefore(int dotsPerInch, string block)
    {
        byte[] plain = Picture();

        byte[] marked = PngResolution.Mark(plain, dotsPerInch);

        Assert.Equal(block.Replace("-", "", StringComparison.Ordinal), Convert.ToHexString(marked, 33, 21));
        byte[] withoutTheBlock = [.. marked[..33], .. marked[54..]];
        Assert.Equal(plain, withoutTheBlock);
        using var read = SKBitmap.Decode(marked);
        Assert.Equal((7, 5), (read.Width, read.Height));
    }

    [Fact]
    public void AHundredAndFiftyDots_Are5906ToTheMetre() =>
        Assert.Equal("00001712", Convert.ToHexString(PngResolution.Mark(Picture(), 150), 41, 4));
}
