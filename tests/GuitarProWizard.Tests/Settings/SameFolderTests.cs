using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>Whether the results on the page still belong to the songs folder (R4-E04-004).</summary>
public sealed class SameFolderTests
{
    [Theory]
    [InlineData(@"C:\Songs", @"C:\Songs", true)]
    [InlineData(@"C:\Songs", @"c:\songs\", true)]
    [InlineData("C:\\Songs\\", "\"C:\\Songs\"", true)]
    [InlineData(@"C:\Songs", @"C:\Other", false)]
    [InlineData(@"C:\Songs", @"C:\Songs\Sub", false)]
    public void IsSameFolder_IgnoresCaseAndAClosingBackslash(string first, string second, bool expected) =>
        Assert.Equal(expected, FolderPaths.IsSameFolder(first, second));

    [Theory]
    [InlineData("C:/Music/Songs", @"C:\Music\Songs")]
    [InlineData(@"C:\Music\X\..\Songs", @"C:\Music\Songs")]
    [InlineData("Songs", "Songs")]
    [InlineData("E:", "E:")]
    [InlineData(@"\\server\share\Songs", @"\\server\share\Songs")]
    [InlineData(@"C:\Music\a<b", @"C:\Music\a<b")]
    public void Clean_GivesAWholePathInWindowsForm(string typed, string expected) => Assert.Equal(expected, FolderPaths.Clean(typed));

    [Fact]
    public void Clean_AVeryLongText_GivesNoError() => Assert.NotEmpty(FolderPaths.Clean(@"C:\" + new string('a', 40_000)));
}
