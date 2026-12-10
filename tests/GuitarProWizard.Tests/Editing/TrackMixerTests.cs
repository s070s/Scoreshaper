using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class TrackMixerTests
{
    private const string ThreeTracks =
        "\\title \"T\" . \\track \"A\" :4 0.6 0.6 0.6 0.6 | \\track \"B\" :4 2.6 2.6 2.6 2.6 | \\track \"C\" :4 3.6 3.6 3.6 3.6 |";

    [Fact]
    public void EveryTrackIsHeard_UntilOneIsMuted()
    {
        var mixer = new TrackMixer(TestSongs.FromAlphaTex(ThreeTracks));
        Assert.Empty(mixer.SilentTracks());

        mixer.SetMuted(1, true);

        Assert.Equal([1], mixer.SilentTracks());
        Assert.True(mixer.IsMuted(1));
    }

    [Fact]
    public void WhileATrackIsSoloed_OnlySoloedTracksAreHeard_EvenAMutedOne()
    {
        var mixer = new TrackMixer(TestSongs.FromAlphaTex(ThreeTracks));
        mixer.SetMuted(0, true);
        mixer.SetSoloed(0, true);
        mixer.SetSoloed(2, true);

        Assert.Equal([1], mixer.SilentTracks());

        mixer.SetSoloed(0, false);
        mixer.SetSoloed(2, false);
        Assert.Equal([0], mixer.SilentTracks());
    }

    [Fact]
    public void ATrackKeepsItsStateWhenTheTrackListChanges_AndChangedIsRaisedOnlyForRealChanges()
    {
        var score = TestSongs.FromAlphaTex(ThreeTracks);
        var mixer = new TrackMixer(score);
        int changes = 0;
        mixer.Changed += (_, _) => changes++;

        mixer.SetMuted(2, true);
        mixer.SetMuted(2, true);
        mixer.SetMuted(7, true);
        var move = new MoveTrackCommand(2, -1);
        Assert.True(move.Apply(score).Success);

        Assert.Equal(1, changes);
        Assert.True(mixer.IsMuted(1));
        Assert.False(mixer.IsMuted(2));
        var delete = new DeleteTrackCommand(1);
        Assert.True(delete.Apply(score).Success);
        Assert.Empty(mixer.SilentTracks());
        delete.Undo(score);
        Assert.Equal([1], mixer.SilentTracks());
    }
}
