using GuitarProWizard.Core.Audio;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.Audio;

/// <summary>A sound file that is not taken, the line about many channels, and what the add-on's texts say about Windows.</summary>
public sealed class RefusedSoundFileTests
{
    [Theory]
    [InlineData("", "This file is damaged.", "clip.mp4: This file is damaged.")]
    [InlineData("C:\\m\\Waves.mp3", "This file is damaged.", "clip.mp4: This file is damaged. Waves.mp3 is still chosen.")]
    [InlineData("C:\\m\\Waves.mp3", "ScoreShaper cannot open clip.mp4.", "ScoreShaper cannot open clip.mp4. Waves.mp3 is still chosen.")]
    [InlineData("C:\\m\\clip.mp4", "This file is damaged.", "clip.mp4: This file is damaged.")]
    public void Refused_NamesTheRefusedFileOnce_AndTheOneThatStays(string staying, string sentence, string expected) =>
        Assert.Equal(expected, AudioChoice.Refused("C:\\m\\clip.mp4", sentence, staying, AudioChoice.StillChosen));

    [Fact]
    public void Refused_InTheEditor_SaysTheEarlierOneStillPlays() =>
        Assert.Equal(
            "clip.mp4: This file is damaged. In Waves.mp3 still plays along.",
            AudioChoice.Refused("clip.mp4", "This file is damaged.", "In Waves.mp3", AudioChoice.StillPlays));

    [Theory]
    [InlineData("AudioViewModel.Job.cs", "AudioChoice.Refused(path, AudioFailures.UnknownFormat, SoundFilePath,")]
    [InlineData("AudioViewModel.Job.cs", "AudioChoice.Refused(path, AudioChoice.NotFound, SoundFilePath,")]
    [InlineData("AudioViewModel.Job.cs", "if (ChoiceProblem.Length == 0)")]
    [InlineData("EditorViewModel.BackingAudio.cs", "Message = AudioChoice.Refused(path, problem, backingEntry?.Path ?? \"\", AudioChoice.StillPlays);")]
    public void TheAppUsesTheSentence(string file, string wiring) =>
        Assert.Contains(wiring, AppSource.File("ViewModels", file), StringComparison.Ordinal);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TheReadingLine_SaysNothingAboutOneOrTwoChannels(int channels) => Assert.Equal("3 s of sound", AudioChoice.WithChannelsNote("3 s of sound", channels));

    [Fact]
    public void TheReadingLine_NamesEightChannels()
    {
        Assert.StartsWith("3 s of sound. This file has 8 channels; they were mixed into one.", AudioChoice.WithChannelsNote("3 s of sound", 8), StringComparison.Ordinal);
    }

    [Fact]
    public void TheAddOnTexts_DoNotSayRunAnyway_TheProgramsStillDo()
    {
        string guide = File.ReadAllText(RepositoryFile.Path("docs", "manual", "guide.md")).ReplaceLineEndings("\n");
        string install = File.ReadAllText(RepositoryFile.Path("release", "itch-install.txt")).ReplaceLineEndings("\n");
        string audioChapter = guide[guide.IndexOf("\n## Audio input", StringComparison.Ordinal)..guide.IndexOf("\n### What it cannot do", StringComparison.Ordinal)];
        string addOnSteps = install[install.IndexOf("\nAudio Add-on (optional", StringComparison.Ordinal)..];

        Assert.DoesNotContain("Run anyway", audioChapter, StringComparison.Ordinal);
        Assert.DoesNotContain("Run anyway", addOnSteps, StringComparison.Ordinal);
        Assert.DoesNotContain("Run anyway", AppSource.File("AudioView.xaml"), StringComparison.Ordinal);
        Assert.DoesNotContain("WindowsWarning", AppSource.File("AudioView.xaml"), StringComparison.Ordinal);
        Assert.Contains("Run anyway", install, StringComparison.Ordinal);
        Assert.Contains("Run anyway", guide, StringComparison.Ordinal);
    }
}
