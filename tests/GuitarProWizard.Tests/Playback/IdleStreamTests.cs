using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Playback;

/// <summary>When the speakers' stream may be stopped, and what starts it again (R1-U10-007).</summary>
public sealed class IdleStreamTests
{
    private const double Limit = IdleStream.QuietLimitMilliseconds;

    private sealed class Clock : IPlaybackClock
    {
        public double Milliseconds { get; set; }
    }

    [Fact]
    public void ThirtyQuietSeconds_EndTheStream()
    {
        var clock = new Clock();
        var idle = new IdleStream(clock);

        clock.Milliseconds = Limit - 1;
        Assert.False(idle.HasRestedLongEnough(isPlaying: false, soundingVoices: 0));
        clock.Milliseconds = Limit;
        Assert.True(idle.HasRestedLongEnough(isPlaying: false, soundingVoices: 0));
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void APlayingSongOrASoundingVoice_KeepsTheStream_AndTheQuietTimeStartsAfterIt(bool isPlaying, int voices)
    {
        var clock = new Clock();
        var idle = new IdleStream(clock);

        clock.Milliseconds = 2 * Limit;
        Assert.False(idle.HasRestedLongEnough(isPlaying, voices));
        clock.Milliseconds += Limit - 1;
        Assert.False(idle.HasRestedLongEnough(isPlaying: false, soundingVoices: 0));
    }

    [Fact]
    public void ANewMessage_StartsTheQuietTimeAgain()
    {
        var clock = new Clock();
        var idle = new IdleStream(clock);

        clock.Milliseconds = Limit;
        idle.Used();

        Assert.False(idle.HasRestedLongEnough(isPlaying: false, soundingVoices: 0));
    }

    [Fact]
    public void EveryMessageToTheSynth_IsTold_SoTheStreamCanStartAgain()
    {
        var synth = new SampledSynth(SampledSynth.LoadBank(RepositoryFile.Path("release", "Sounds", "GeneralUser-GS.sf2")));
        int told = 0;
        synth.MessageSent += () => told++;

        synth.Send(SoundEvent.NoteOnKind | (60 << 8) | (100 << 16));

        Assert.Equal(1, told);
    }
}
