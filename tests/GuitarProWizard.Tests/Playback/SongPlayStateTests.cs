using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Playback;

public class SongPlayStateTests
{
    private static readonly TimeSpan Start = TimeSpan.FromSeconds(78);

    [Fact]
    public void WhileASongWaitsForTheSounds_ItsPositionIsTheAskedStart()
    {
        var state = new SongPlayState();

        state.Wait(Start);

        Assert.True(state.HasSound);
        Assert.False(state.HasStarted);
        Assert.Equal(Start, state.WaitingPosition);
    }

    [Fact]
    public void AStartedAndAClearedSong_HaveNoWaitingPosition()
    {
        var state = new SongPlayState();
        state.Wait(Start);
        state.Start();
        Assert.True(state.HasStarted);
        Assert.Equal(TimeSpan.Zero, state.WaitingPosition);

        state.Clear();

        Assert.False(state.HasSound);
        Assert.False(state.HasStarted);
        Assert.Equal(TimeSpan.Zero, state.WaitingPosition);
    }

    [Theory]
    [InlineData(true, false, false, RecordStart.Wait)]
    [InlineData(true, true, false, RecordStart.Wait)]
    [InlineData(false, true, false, RecordStart.Wait)]
    [InlineData(false, true, true, RecordStart.Join)]
    [InlineData(true, true, true, RecordStart.Join)]
    [InlineData(false, false, false, RecordStart.Play)]
    public void Record_WaitsForTheSounds_AndJoinsOnlyAPlayThatHasStarted(bool soundsAreLoading, bool isPlaying, bool hasStarted, RecordStart expected) =>
        Assert.Equal(expected, SongPlayState.ForRecording(soundsAreLoading, isPlaying, hasStarted));
}
