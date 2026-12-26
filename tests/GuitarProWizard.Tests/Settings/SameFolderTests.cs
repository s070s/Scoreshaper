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
}
