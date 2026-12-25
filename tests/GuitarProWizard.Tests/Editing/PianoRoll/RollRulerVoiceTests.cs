using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A click on the ruler finds the beat in the voice the cursor edits (R1-C11-002).</summary>
public class RollRulerVoiceTests
{
    private const int Quarter = 960;
    private const int BarTicks = 4 * Quarter;
    private const string TwoVoices = "\\title \"T\" . \\voice :8 1.6 1.6 1.6 1.6 1.6 1.6 1.6 1.6 | :4 1.6 1.6 1.6 1.6 | \\voice :2 3.5 3.5 | ";

    [Theory]
    [InlineData(Quarter, 0, 2)]
    [InlineData(Quarter, 1, 0)]
    [InlineData(3 * Quarter, 1, 1)]
    public void BeatAt_LooksInTheEditedVoice(long tick, int voice, int beat)
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);

        var position = RollPlayLine.BeatAt(score, RollTimeMap.From(score), 0, tick, voice: voice);

        Assert.Equal((0, voice, beat), (position!.Bar, position.Voice, position.Beat));
    }

    [Fact]
    public void BeatAt_InABarWithoutTheVoice_GivesTheBeatOfVoiceOne()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);

        var position = RollPlayLine.BeatAt(score, RollTimeMap.From(score), 0, BarTicks + Quarter, voice: 1);

        Assert.Equal((1, 0, 1), (position!.Bar, position.Voice, position.Beat));
    }
}
