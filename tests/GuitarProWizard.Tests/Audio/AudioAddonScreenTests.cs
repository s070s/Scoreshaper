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
        Assert.Equal(["Sound file", "What is in it", "Find the notes", "Check the notes"], AudioAddonScreen.Stages.Select(stage => stage.Name));
        Assert.Equal("Audio input needs the free Audio Add-on", AudioAddonScreen.MissingTitle);
        Assert.Equal("Audio", AudioAddonScreen.AreaTitle);
        Assert.DoesNotContain('_', string.Concat(AudioAddonScreen.Stages.Select(stage => stage.Name)));
    }

    [Fact]
    public void TheAboutLine_NamesBothModels_InOneLine()
    {
        // AU-0083: one About line of the add-on screen names Basic Pitch and beat_this.
        Assert.StartsWith("About: ", AudioAddonScreen.About, StringComparison.Ordinal);
        Assert.Contains("Basic Pitch", AudioAddonScreen.About, StringComparison.Ordinal);
        Assert.Contains("beat_this", AudioAddonScreen.About, StringComparison.Ordinal);
        Assert.DoesNotContain('\n', AudioAddonScreen.About);
    }

    // --- SS-AU2-FAILS: the sentences about the add-on itself, shown on its problem screen ---

    [Fact]
    public void TheFailureSentences_ArePlain_AndNameWhatToDo()
    {
        Assert.Equal("Windows blocked a file of the Audio Add-on. Allow it (in the file's Properties, or in your security program), then press Check again.", AudioFailures.NativeBlocked);
        Assert.Equal("The Audio Add-on needs the Microsoft Visual C++ 2015-2022 Redistributable (x64), which does not come with it. Install it from Microsoft, then press Check again.", AudioFailures.RuntimeMissing);
        Assert.Equal("This sound file is too big for this PC. Try a shorter part of it.", AudioFailures.OutOfMemory);
        Assert.Equal("recorded at 8 kHz, so high notes may be missing", AudioFailures.LowSampleRate(8000));
        Assert.All(new[] { AudioFailures.NativeBlocked, AudioFailures.RuntimeMissing, AudioFailures.OutOfMemory, AudioFailures.TooLong },
            sentence => Assert.DoesNotContain("Exception", sentence, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("Windows blocked a file of the Audio Add-on. Allow it (in the file's Properties, or in your security program), then press Check again.", true)]
    [InlineData("The Audio Add-on needs the Microsoft Visual C++ 2015-2022 Redistributable (x64), which does not come with it. Install it from Microsoft, then press Check again.", true)]
    [InlineData("Download the add-on again: models/beat_this_small0.onnx is damaged.", true)]
    [InlineData("This sound file is too big for this PC. Try a shorter part of it.", false)]
    [InlineData("This sound file is longer than 10 minutes. Cut it into parts and run each.", false)]
    [InlineData("Something went wrong while listening to this sound file. Try again, or export the file again.", false)]
    public void IsAddonProblem_IsTrueOnlyForTheSentencesAboutTheAddonItself(string sentence, bool expected) =>
        Assert.Equal(expected, AudioFailures.IsAddonProblem(sentence));

    [Fact]
    public void ABlockedFileFoundByAJob_ShowsTheProblemScreenWithItsSentence_AndCheckAgainLooksAgain()
    {
        AudioAddonScreen screen = ScreenFor(_ => NotInstalled());
        screen.Check();

        bool shown = screen.ShowJobProblem(AudioFailures.NativeBlocked);

        Assert.True(shown);
        Assert.Equal(AudioScreen.AddonProblem, screen.Screen);
        Assert.Equal(AudioFailures.NativeBlocked, screen.ProblemText);
        Assert.Equal(AudioAddonScreen.ProblemTitle, screen.Title);
        Assert.False(screen.ShowMissingText);

        screen.Check();

        Assert.Equal(AudioScreen.AddonMissing, screen.Screen);
        Assert.Equal("", screen.ProblemText);
    }

    [Fact]
    public void AnotherSentenceFromAJob_IsNotAnAddonProblem_AndChangesNothing()
    {
        AudioAddonScreen screen = ScreenFor(_ => NotInstalled());
        screen.Check();

        bool shown = screen.ShowJobProblem(AudioFailures.OutOfMemory);

        Assert.False(shown);
        Assert.Equal(AudioScreen.AddonMissing, screen.Screen);
        Assert.Equal("", screen.ProblemText);
    }
}
