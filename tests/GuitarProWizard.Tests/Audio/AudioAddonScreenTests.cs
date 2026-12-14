using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Audio;

/// <summary>Which screen the Audio area shows, what Check again does, and the fixed texts and address.</summary>
public sealed class AudioAddonScreenTests
{
    private readonly WizardSettings settings = new();
    private int saves;

    private AudioAddonScreen ScreenFor(Func<WizardSettings, AddonLookup> find) => new(find, () => settings, () => saves++);

    private static AddonLookup NotInstalled() => new(AddonState.NotInstalled, null, "");

    [Fact]
    public void BeforeAnyCheck_NothingIsChecked_AndTheMissingScreenIsTheStart()
    {
        AudioAddonScreen screen = ScreenFor(_ => NotInstalled());

        Assert.False(screen.HasChecked);
        Assert.Equal(AudioScreen.AddonMissing, screen.Screen);
    }

    [Fact]
    public void NotInstalled_ShowsTheMissingScreenWithoutASentence()
    {
        AudioAddonScreen screen = ScreenFor(_ => NotInstalled());

        screen.Check();

        Assert.Equal(AudioScreen.AddonMissing, screen.Screen);
        Assert.Equal("", screen.ProblemText);
        Assert.Equal(0, saves);
    }

    [Fact]
    public void Damaged_ShowsItsSentenceOnTheSameScreen()
    {
        string sentence = AddonMessages.Damaged("NAudio.Core.dll");
        AudioAddonScreen screen = ScreenFor(_ => new AddonLookup(AddonState.Problem, null, sentence));

        screen.Check();

        Assert.Equal(AudioScreen.AddonProblem, screen.Screen);
        Assert.Equal(sentence, screen.ProblemText);
        Assert.Equal("The Audio Add-on cannot be used", screen.Title);
        Assert.False(screen.ShowMissingText);
    }

    [Fact]
    public void NotInstalled_KeepsTheFirstInstallTitleAndText()
    {
        AudioAddonScreen screen = ScreenFor(_ => NotInstalled());

        screen.Check();

        Assert.Equal(AudioAddonScreen.MissingTitle, screen.Title);
        Assert.True(screen.ShowMissingText);
    }

    [Fact]
    public void CheckAgain_AfterTheAddonWasUnzipped_ShowsTheStagesWithoutARestart()
    {
        bool unzipped = false;
        AudioAddonScreen screen = ScreenFor(_ => unzipped ? new AddonLookup(AddonState.Ready, null, "") : NotInstalled());
        screen.Check();
        Assert.Equal(AudioScreen.AddonMissing, screen.Screen);

        unzipped = true;
        screen.Check();

        Assert.Equal(AudioScreen.Stages, screen.Screen);
        Assert.Equal("", screen.ProblemText);
    }

    [Fact]
    public void CheckAgain_AfterTheAddonWasRemoved_GoesBackToTheMissingScreen()
    {
        bool installed = true;
        AudioAddonScreen screen = ScreenFor(_ => installed ? new AddonLookup(AddonState.Ready, null, "") : NotInstalled());
        screen.Check();

        installed = false;
        screen.Check();

        Assert.Equal(AudioScreen.AddonMissing, screen.Screen);
    }

    [Fact]
    public void SettingsAreSavedOnlyWhenTheCheckStoredANewVersion()
    {
        AudioAddonScreen screen = ScreenFor(given =>
        {
            given.CheckedAddonVersion = "1.2.4";
            return new AddonLookup(AddonState.Ready, null, "");
        });

        screen.Check();
        screen.Check();

        Assert.Equal(1, saves);
    }

    [Fact]
    public void CheckOnce_LooksOnlyTheFirstTime()
    {
        int looks = 0;
        AudioAddonScreen screen = ScreenFor(_ =>
        {
            looks++;
            return NotInstalled();
        });

        screen.CheckOnce();
        screen.CheckOnce();

        Assert.Equal(1, looks);
    }

    [Fact]
    public void RealLocator_WithoutAnAddonFolder_ShowsTheMissingScreen()
    {
        string appFolder = Path.Combine(Path.GetTempPath(), "claude", "audio-screen-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(appFolder);
        try
        {
            AudioAddonScreen screen = ScreenFor(new AddonLocator(appFolder).Find);

            screen.Check();

            Assert.Equal(AudioScreen.AddonMissing, screen.Screen);
        }
        finally
        {
            Directory.Delete(appFolder, recursive: true);
        }
    }

    [Fact]
    public void TheDownloadPageIsTheItchPageOfTheApp_AndTheStagesAreFour()
    {
        Assert.Equal("https://s070s.itch.io/scoreshaper", AudioAddonScreen.DownloadUrl);
        Assert.Equal(["Sound file", "What is in it", "Find the notes", "Check the notes"], AudioAddonScreen.StageNames);
        Assert.Equal("Audio input needs the free Audio Add-on", AudioAddonScreen.MissingTitle);
        Assert.Equal("Audio", AudioAddonScreen.AreaTitle);
        Assert.DoesNotContain('_', string.Concat(AudioAddonScreen.StageNames));
    }
}
