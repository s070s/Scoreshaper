using GuitarProWizard.Core.Audio;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Audio;

/// <summary>The result page says what became of a recording with more than two channels.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class ManyChannelsResultTests
{
    private static AudioResultScreen Screen(int channels)
    {
        var beats = Enumerable.Range(0, 16).Select(index => index * 0.5).ToList();
        var job = new AudioJobResult([new FoundNote(52, 0, 0.4, Sure: true, 52, AfterBend: false)], beats, 120,
            new TempoChoice(60, beats), new TempoChoice(240, beats), SourceChannels: channels);
        return new AudioResultScreen(job, AudioKind.Guitar, "C:\\music\\Riff.wav");
    }

    [Fact]
    public void ARecordingWithEightChannels_IsNamedOnTheResultPage() =>
        Assert.Equal("This file has 8 channels; they were mixed into one. For one instrument alone, export its channel as a file of its own.",
            Screen(8).ManyChannelsNotice);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void ARecordingWithOneOrTwoChannels_SaysNothing(int channels) =>
        Assert.Equal("", Screen(channels).ManyChannelsNotice);

    [Fact]
    public void TheAddOnHandsTheCountOver_AndThePageShowsTheLine()
    {
        Assert.Contains("audio.ClaimedSeconds, audio.SourceChannels);", AppSource.File("..", "GuitarProWizard.AudioAddon", "AudioAddonJob.cs"));
        Assert.Contains("{Binding Audio.ManyChannelsNotice}", AppSource.File("AudioView.xaml"));
        Assert.Contains("OnPropertyChanged(nameof(ManyChannelsNotice));", AppSource.File("ViewModels", "AudioViewModel.Result.cs"));
    }
}
