using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Playback;

[Collection(AlphaTabCollection.Name)]
public class SongPlayStateTests
{
    private static readonly TimeSpan Start = TimeSpan.FromSeconds(78);

    private static WaitingStart From(TimeSpan start) => new(SoundTimeline.From(MidiWriter.ToBytes(TestSongs.FromAlphaTex(":4 3.6 r r r |"))), start, [], 100, null);

    [Fact]
    public void WhileASongWaitsForTheSounds_ItsPositionIsTheAskedStart()
    {
        var state = new SongPlayState();

        state.Wait(From(Start));

        Assert.True(state.HasSound);
        Assert.False(state.HasStarted);
        Assert.Equal(Start, state.WaitingPosition);
    }

    [Fact]
    public void AStartedAndAClearedSong_HaveNoWaitingPosition()
    {
        var state = new SongPlayState();
        state.Wait(From(Start));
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
