using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

// Not namespace ...Tests.Settings: that name would hide the "Settings" variables of the other tests.
namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>The save folder that is filled in by itself: next to the songs folder, never replacing a folder the buyer chose.</summary>
public sealed class DefaultSaveFolderTests
{
    [Theory]
    [InlineData(@"C:\Songs", @"C:\Songs - ScoreShaper")]
    [InlineData(@"C:\Songs\", @"C:\Songs - ScoreShaper")]
    [InlineData(@"C:\Music\Guitar Pro\", @"C:\Music\Guitar Pro - ScoreShaper")]
    [InlineData(@"""C:\Songs""", @"C:\Songs - ScoreShaper")]
    [InlineData(@"\\server\share\Songs", @"\\server\share\Songs - ScoreShaper")]
    [InlineData(@"\\server\share\Songs\", @"\\server\share\Songs - ScoreShaper")]
    public void For_PutsTheFolderNextToTheSongsFolder(string songsFolder, string expected)
    {
        Assert.Equal(expected, DefaultSaveFolder.For(songsFolder));
    }

    [Theory]
    [InlineData(@"E:\", @"E:\ScoreShaper results")]
    [InlineData(@"E:", @"E:\ScoreShaper results")]
    [InlineData(@"\\server\share", @"\\server\share\ScoreShaper results")]
    [InlineData(@"\\server\share\", @"\\server\share\ScoreShaper results")]
    public void For_ADriveOrShareRootGetsAFolderInsideIt(string songsFolder, string expected)
    {
        Assert.Equal(expected, DefaultSaveFolder.For(songsFolder));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Songs")]
    public void For_NothingUsableYetGivesNoFolder(string songsFolder)
    {
        Assert.Equal("", DefaultSaveFolder.For(songsFolder));
    }

    [Theory]
    [InlineData(@"C:\Songs")]
    [InlineData(@"C:\Songs\")]
    [InlineData(@"C:\Music\Guitar Pro")]
    [InlineData(@"\\server\share\Songs")]
    public void For_NeverIsInsideTheSongsFolder(string songsFolder)
    {
        string saveFolder = DefaultSaveFolder.For(songsFolder);

        Assert.NotEqual("", saveFolder);
        Assert.False(SourceScanner.IsSameOrInside(saveFolder, songsFolder));
        Assert.False(SourceScanner.IsSameOrInside(songsFolder, saveFolder));
    }

    [Theory]
    [InlineData(@"E:\Songs", @"E:\", true)]
    [InlineData(@"E:\", @"E:\", true)]
    [InlineData(@"D:\Songs", @"E:\", false)]
    public void IsSameOrInside_KnowsWhatIsOnADrive(string folder, string drive, bool expected)
    {
        Assert.Equal(expected, SourceScanner.IsSameOrInside(folder, drive));
    }

    [Fact]
    public void NormalizeFolder_GivesTheTopOfADriveOneBackslash()
    {
        Assert.Equal(@"E:\", SourceScanner.NormalizeFolder(@"E:\"));
    }

    [Fact]
    public void ASaveFolderThatIsTheDriveOfTheSongsFolder_IsRefused()
    {
        using var temp = new TempFolder("drivesave");
        var settings = new WizardSettings();
        settings.Input.InputFolder = temp.Path;
        settings.Output.OutputFolder = Path.GetPathRoot(temp.Path)!;

        var problems = SettingsValidator.Validate(settings);

        Assert.Contains(problems, problem => problem.Field == "Output.OutputFolder");
    }

    [Fact]
    public void TheTopOfADrive_IsItsOwnRealPathAndScansWithoutAnUnreadableFolder()
    {
        string drive = Path.GetPathRoot(Path.GetTempPath())!;
        var unreadable = new List<string>();

        SourceScanner.Scan(new InputSettings { InputFolder = drive, IncludeSubfolders = false }, Path.Combine(Path.GetTempPath(), "gpw-out"), unreadable);

        Assert.Equal(drive, RealPaths.Of(drive));
        Assert.Empty(unreadable);
    }

    [Fact]
    public void AfterSongsFolderChange_FillsAnEmptySaveFolder()
    {
        string result = DefaultSaveFolder.AfterSongsFolderChange("", @"C:\Songs", "");

        Assert.Equal(@"C:\Songs - ScoreShaper", result);
    }

    [Fact]
    public void AfterSongsFolderChange_FollowsTheSongsFolderWhileTheSaveFolderIsStillTheDefault()
    {
        string result = DefaultSaveFolder.AfterSongsFolderChange(@"C:\Songs", @"D:\Other", @"C:\Songs - ScoreShaper");

        Assert.Equal(@"D:\Other - ScoreShaper", result);
    }

    [Fact]
    public void AfterSongsFolderChange_KeepsAFolderTheBuyerChose()
    {
        string result = DefaultSaveFolder.AfterSongsFolderChange(@"C:\Songs", @"D:\Other", @"E:\My results");

        Assert.Equal(@"E:\My results", result);
    }

    [Fact]
    public void AfterSongsFolderChange_KeepsAChosenFolderEvenWhenTheSongsFolderIsEmptiedAndFilledAgain()
    {
        string afterClearing = DefaultSaveFolder.AfterSongsFolderChange(@"C:\Songs", "", @"E:\My results");
        string afterFilling = DefaultSaveFolder.AfterSongsFolderChange("", @"C:\Songs", afterClearing);

        Assert.Equal(@"E:\My results", afterFilling);
    }

    [Fact]
    public void AfterSongsFolderChange_RecognisesTheDefaultWhateverTheLetterCaseAndTrailingSlash()
    {
        string result = DefaultSaveFolder.AfterSongsFolderChange(@"C:\Songs\", @"C:\More", @"c:\songs - scoreshaper");

        Assert.Equal(@"C:\More - ScoreShaper", result);
    }
}
