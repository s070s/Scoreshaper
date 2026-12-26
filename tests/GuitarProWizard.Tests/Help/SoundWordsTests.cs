using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Help;

/// <summary>The play buttons play the sound chosen under All settings, Sound, so no text promises Windows' own sound for them.</summary>
public class SoundWordsTests
{
    [Theory]
    [InlineData("docs", "manual", "guide.md")]
    [InlineData("release", "STORE-LISTING.md")]
    [InlineData("README.md")]
    [InlineData("src", "GuitarProWizard.App", "ViewModels", "MainViewModel.Play.cs")]
    public void NoTextSaysThePlayButtonsUseWindowsSimpleSound(params string[] names)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        string text = File.ReadAllText(Path.Combine([folder.FullName, .. names]));

        Assert.DoesNotContain("Windows' simple built-in", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Windows' built-in General MIDI", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTooltipOfPlayNamesNoSound() =>
        Assert.Contains("Hear the selected part (a quick preview, not Guitar Pro's sound)", AppSource.File("ViewModels", "MainViewModel.Play.cs"), StringComparison.Ordinal);
}
