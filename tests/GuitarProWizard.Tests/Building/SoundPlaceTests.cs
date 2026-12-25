using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Building;

/// <summary>The beat of a bar on which a sound change is heard.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class SoundPlaceTests
{
    private static Bar TwoVoiceBar(bool isFirstEmpty, bool isSecondEmpty)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" \\voice :1 3.6 | \\voice :1 5.6 |");
        var bar = score.Tracks[0].Staves[0].Bars[0];
        bar.Voices[0].Beats[0].IsEmpty = isFirstEmpty;
        bar.Voices[1].Beats[0].IsEmpty = isSecondEmpty;
        score.Finish(new AlphaTab.Settings());
        return bar;
    }

    [Theory]
    [InlineData(false, false, 0)]
    [InlineData(true, false, 1)]
    [InlineData(true, true, 0)]
    public void HeardBeat_IsOnTheFirstVoiceThatIsUsed_ElseOnVoiceOne(bool isFirstEmpty, bool isSecondEmpty, int voice)
    {
        var bar = TwoVoiceBar(isFirstEmpty, isSecondEmpty);

        Assert.Same(bar.Voices[voice].Beats[0], SoundPlace.HeardBeat(bar));
    }
}
