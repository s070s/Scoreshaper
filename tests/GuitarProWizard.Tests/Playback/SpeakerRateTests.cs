using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Playback;

public class SpeakerRateTests
{
    [Theory]
    [InlineData(8000, 48000)]
    [InlineData(16000, 16000)]
    [InlineData(44100, 44100)]
    [InlineData(48000, 48000)]
    [InlineData(192000, 192000)]
    [InlineData(352800, 48000)]
    [InlineData(384000, 48000)]
    public void TheEngine_GetsARateItTakes(int speakers, int engine) => Assert.Equal(engine, SpeakerRate.ForEngine(speakers));

    [Fact]
    public void ASynth_CanBeMadeAtTheEndsOfTheRange()
    {
        var bank = SampledSynth.LoadBank(RepositoryFile.Path("release", "Sounds", "GeneralUser-GS.sf2"));

        foreach (int speakers in (int[])[16000, 192000, 384000])
        {
            Assert.Equal(SpeakerRate.ForEngine(speakers), new SampledSynth(bank, SpeakerRate.ForEngine(speakers)).SampleRate);
        }
    }
}
