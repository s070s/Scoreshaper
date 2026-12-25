using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Playback;

/// <summary>The sentences the five playback keys speak (SS-QB-C13-B06).</summary>
public class PlaySettingWordsTests
{
    [Fact]
    public void EachSwitch_SaysOnAndOff()
    {
        Assert.Equal(["Loop on", "Loop off"], [PlaySettingWords.Loop(true), PlaySettingWords.Loop(false)]);
        Assert.Equal(["Metronome on", "Metronome off"], [PlaySettingWords.Metronome(true), PlaySettingWords.Metronome(false)]);
        Assert.Equal(["Count-in on", "Count-in off"], [PlaySettingWords.CountIn(true), PlaySettingWords.CountIn(false)]);
    }

    [Fact]
    public void Speed_SaysThePercent_OneStepSlowerAndFaster_AndAtAStepPastAnEnd()
    {
        Assert.Equal("Speed 90 percent", PlaySettingWords.Speed(PlaybackSpeeds.Step(100, -1)));
        Assert.Equal("Speed 110 percent", PlaySettingWords.Speed(PlaybackSpeeds.Step(100, 1)));
        Assert.Equal("Speed 50 percent, the slowest", PlaySettingWords.Speed(PlaybackSpeeds.Step(50, -1)));
        Assert.Equal("Speed 150 percent, the fastest", PlaySettingWords.Speed(PlaybackSpeeds.Step(150, 1)));
    }
}
