using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>Each Look choice maps to one theme dictionary, one colour and one motion answer.</summary>
public class LookChoicesTests
{
    [Theory]
    [InlineData(LookTheme.Windows, false, "Fluent.Light.xaml")]
    [InlineData(LookTheme.Windows, true, "Fluent.Dark.xaml")]
    [InlineData(LookTheme.Light, true, "Fluent.Light.xaml")]
    [InlineData(LookTheme.Dark, false, "Fluent.Dark.xaml")]
    public void FluentDictionary_NamesTheFileOfEachTheme(LookTheme theme, bool windowsIsDark, string expected) =>
        Assert.Equal(expected, LookChoices.FluentDictionary(theme, highContrast: false, windowsIsDark));

    [Theory]
    [InlineData(LookTheme.Windows)]
    [InlineData(LookTheme.Light)]
    [InlineData(LookTheme.Dark)]
    public void FluentDictionary_HighContrast_NamesTheContrastColours(LookTheme theme)
    {
        Assert.Equal("Fluent.HC.xaml", LookChoices.FluentDictionary(theme, highContrast: true, windowsIsDark: false));
        Assert.Equal("Fluent.HC.xaml", LookChoices.FluentDictionary(theme, highContrast: true, windowsIsDark: true));
    }

    [Fact]
    public void FluentDictionary_NeverNamesTheBareFile()
    {
        bool[] switches = [false, true];
        var names = from theme in Enum.GetValues<LookTheme>()
                    from highContrast in switches
                    from windowsIsDark in switches
                    select LookChoices.FluentDictionary(theme, highContrast, windowsIsDark);

        Assert.DoesNotContain("Fluent.xaml", names);
    }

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
