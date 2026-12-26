using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Playback;

/// <summary>When the sampled sound is tried again after it failed, and when its output is on the wrong device.</summary>
public sealed class SampledSoundFailuresTests
{
    private const string Bank = "bank.sf2";

    [Fact]
    public void SpeakersThatFailedOnce_AreTriedAgainByPlay_NotByAKey()
    {
        var failures = new SampledSoundFailures();

        failures.SpeakersFailed(Bank);

        Assert.True(failures.MayLoad(Bank, SoundAsker.Play));
        Assert.False(failures.MayLoad(Bank, SoundAsker.KeyboardKey));
        Assert.False(failures.MayLoad(Bank, SoundAsker.AfterLoad));
    }

    [Fact]
    public void ABankThatCannotBeRead_StaysFailedUntilWindowsSoundIsChosen()
    {
        var failures = new SampledSoundFailures();
        failures.BankUnreadable(Bank);

        Assert.False(failures.MayLoad(Bank, SoundAsker.Play));
        Assert.True(failures.MayLoad("other.sf2", SoundAsker.Play));

        failures.Clear();

        Assert.True(failures.MayLoad(Bank, SoundAsker.Play));
    }

    [Theory]
    [InlineData("speakers", "headphones", true)]
    [InlineData("speakers", "speakers", false)]
    [InlineData(null, "headphones", false)]
    [InlineData("speakers", null, false)]
    public void AnOutputOnAnotherDeviceThanTheDefault_IsOpenedAgain(string? open, string? defaultNow, bool isOther)
    {
        Assert.Equal(isOther, SampledSoundFailures.IsOtherDevice(open, defaultNow));
    }
}
