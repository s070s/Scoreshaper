using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>A drop on the first step: which folder is taken and what is said about it; the smallest size of the window on small screens.</summary>
public class DroppedSongsFolderTests
{
    private static readonly string Songs = Path.Combine("C:", "Songs");
    private static readonly string Others = Path.Combine("C:", "Others");

    private static bool IsFolder(string path) => path == Songs || path == Others;

    [Fact]
    public void OneFolder_NeedsNoSentence_AndTwoFoldersAreSaid()
    {
        Assert.Equal((Songs, ""), DroppedSongsFolder.Take([Songs], IsFolder));
        Assert.Equal((Songs, $"Several folders were dropped; using {Songs}. "), DroppedSongsFolder.Take([Songs, Others], IsFolder));
    }

    [Fact]
    public void DroppedSongFiles_SayThatTheWholeFolderIsRead()
    {
        string first = Path.Combine(Songs, "one.gp5");
        string[] five = [first, Path.Combine(Songs, "2.gp"), Path.Combine(Songs, "3.gpx"), Path.Combine(Songs, "4.gp4"), Path.Combine(Songs, "5.txt")];

        Assert.Equal((Songs, "Using the folder of this song: every song in it is read. "), DroppedSongsFolder.Take([first], IsFolder));
        Assert.Equal((Songs, "Using the folder of these songs: every song in it is read. "), DroppedSongsFolder.Take(five, IsFolder));
    }

    [Fact]
    public void FilesOfTwoFolders_AreSaidAsSeveralFolders_AndAPictureSaysNothingAboutSongs()
    {
        string[] two = [Path.Combine(Songs, "one.gp5"), Path.Combine(Others, "two.gp5")];

        Assert.Equal((Songs, $"Several folders were dropped; using {Songs}. "), DroppedSongsFolder.Take(two, IsFolder));
        Assert.Equal(("", DroppedSongsFolder.NoSongSentence), DroppedSongsFolder.Take([Path.Combine(Songs, "cover.png")], IsFolder));
    }

    [Theory]
    [InlineData("Songs.lnk", DroppedSongsFolder.ShortcutSentence)]
    [InlineData("songs.ZIP", DroppedSongsFolder.ZipSentence)]
    [InlineData("cover.jpg", DroppedSongsFolder.NoSongSentence)]
    public void WhatIsNeitherAFolderNorASong_LeavesTheFolder_AndSaysWhy(string name, string sentence) =>
        Assert.Equal(("", sentence), DroppedSongsFolder.Take([Path.Combine(Songs, name)], IsFolder));

    [Fact]
    public void AFolderWithADotInItsName_IsTaken_AndAPictureBesideAFolderIsPassedOver()
    {
        string dotted = Path.Combine("C:", "Songs.v2");

        Assert.Equal((dotted, ""), DroppedSongsFolder.Take([dotted], path => path == dotted));
        Assert.Equal((Songs, ""), DroppedSongsFolder.Take([Path.Combine(Others, "cover.jpg"), Songs], IsFolder));
    }

    [Theory]
    [InlineData(1920, 1040, 1.0, 900, 600)]
    [InlineData(1366, 708, 1.25, 900, 566.4)]
    [InlineData(800, 700, 1.0, 800, 600)]
    public void TheSmallestWindow_FitsTheScreen_AndIsNeverBelowTheFullScreenSize(double width, double height, double scale, double minimumWidth, double minimumHeight)
    {
        var smallest = WindowPlacement.SmallestOn(new ScreenArea(0, 0, width, height, scale), 900, 600);

        Assert.Equal((minimumWidth, minimumHeight), smallest);
    }

    [Fact]
    public void TheWindow_UsesTheDropRule_AndFitsItsSmallestSizeToTheScreen()
    {
        string window = AppSource.File("MainWindow.xaml.cs");

        Assert.Contains("DroppedSongsFolder.Take(paths, Directory.Exists)", window);
        Assert.Contains("WindowPlacementKeeper.FitMinimum(this)", window);
    }
}
