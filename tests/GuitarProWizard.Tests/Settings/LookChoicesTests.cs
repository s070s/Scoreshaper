using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>Each Look choice maps to one theme dictionary, one colour and one motion answer.</summary>
public class LookChoicesTests
{
    [Theory]
    [InlineData(LookTheme.Windows, "Fluent.xaml")]
    [InlineData(LookTheme.Light, "Fluent.Light.xaml")]
    [InlineData(LookTheme.Dark, "Fluent.Dark.xaml")]
    public void FluentDictionary_NamesTheFileOfEachTheme(LookTheme theme, string expected) =>
        Assert.Equal(expected, LookChoices.FluentDictionary(theme));

    [Theory]
    [InlineData(LookTheme.Windows)]
    [InlineData(LookTheme.Light)]
    [InlineData(LookTheme.Dark)]
    public void FluentDictionary_HighContrast_AlwaysFollowsWindows(LookTheme theme) =>
        Assert.Equal("Fluent.xaml", LookChoices.FluentDictionary(theme, highContrast: true));

    [Fact]
    public void FluentDictionary_NoHighContrast_KeepsTheChosenTheme() =>
        Assert.Equal("Fluent.Dark.xaml", LookChoices.FluentDictionary(LookTheme.Dark, highContrast: false));

    [Theory]
    [InlineData(LookTheme.Windows, true, true)]
    [InlineData(LookTheme.Windows, false, false)]
    [InlineData(LookTheme.Light, true, false)]
    [InlineData(LookTheme.Dark, false, true)]
    public void IsDark_FollowsWindowsOnlyForTheWindowsTheme(LookTheme theme, bool windowsIsDark, bool expected) =>
        Assert.Equal(expected, LookChoices.IsDark(theme, windowsIsDark));

    [Fact]
    public void MainColourFor_ScoreShaperBlue_IsDarkerOnLightAndLighterOnDark()
    {
        Assert.Equal(new Rgb(0x00, 0x67, 0xC0), LookChoices.MainColourFor(LookColour.ScoreShaperBlue, isDark: false));
        Assert.Equal(new Rgb(0x4C, 0xC2, 0xFF), LookChoices.MainColourFor(LookColour.ScoreShaperBlue, isDark: true));
    }

    [Fact]
    public void MainColourFor_WindowsColour_GivesNoColourSoWindowsOwnAccentStays()
    {
        Assert.Null(LookChoices.MainColourFor(LookColour.Windows, isDark: false));
        Assert.Null(LookChoices.MainColourFor(LookColour.Windows, isDark: true));
    }

    [Theory]
    [InlineData(LookMotion.FollowWindows, true, true)]
    [InlineData(LookMotion.FollowWindows, false, false)]
    [InlineData(LookMotion.Off, true, false)]
    [InlineData(LookMotion.Off, false, false)]
    public void AnimationsAreOn_NeedsBothTheChoiceAndWindows(LookMotion motion, bool windowsAnimates, bool expected) =>
        Assert.Equal(expected, LookChoices.AnimationsAreOn(motion, windowsAnimates));

    [Fact]
    public void LookSettings_Defaults_AreWindowsScoreShaperBlueAndFollowWindows()
    {
        var look = new LookSettings();

        Assert.Equal((LookTheme.Windows, LookColour.ScoreShaperBlue, LookMotion.FollowWindows), (look.Theme, look.MainColour, look.Motion));
    }
}
