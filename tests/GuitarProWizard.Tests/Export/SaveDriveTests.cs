using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Tests.Export;

/// <summary>The drive that is asked for its free space and its Recycle Bin is the one a folder really leads to.</summary>
public sealed class SaveDriveTests
{
    [Theory]
    [InlineData(@"C:\Users\Ann\Music\Riffs", @"D:\")]
    [InlineData(@"C:\Users\Ann\Nas\Riffs", null)]
    [InlineData(@"C:\Users\Ann\Plain", @"C:\")]
    [InlineData(@"\\server\share\Riffs", null)]
    public void DriveToAsk_IsTheDriveTheFolderLeadsTo(string folder, string? expected)
    {
        using var links = RealPaths.AskInstead(path => path switch
        {
            @"C:\Users\Ann\Music\Riffs" => @"D:\Music\Riffs",
            @"C:\Users\Ann\Nas\Riffs" => @"\\server\share\Riffs",
            _ => "",
        });

        Assert.Equal(expected, DiskSpace.DriveToAsk(folder));
    }

    [Fact]
    public void AFolderThatIsNotThereYet_HasTheDriveOfItsNearestParent()
    {
        using var temp = new TempFolder("savedrive");

        Assert.Equal(Path.GetPathRoot(temp.Path), DiskSpace.DriveToAsk(Path.Combine(temp.Path, "not", "there")));
    }

    [Fact]
    public void AFolderThatLeadsToTheNetwork_HasNoRecycleBin()
    {
        using var temp = new TempFolder("savedrive");
        string song = Path.Combine(temp.Path, "song.gp");
        Assert.True(RecycleBin.HasRecycleBin(song));

        using var links = RealPaths.AskInstead(_ => @"\\server\share\song.gp");

        Assert.False(RecycleBin.HasRecycleBin(song));
    }
}
