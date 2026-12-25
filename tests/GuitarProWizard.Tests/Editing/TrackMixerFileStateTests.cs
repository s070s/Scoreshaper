using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The mute and solo a song file holds are shown and played; Duplicate track copies the keyswitch map.</summary>
public sealed class TrackMixerFileStateTests
{
    private const int Snare = 38;
    private const int Lead = 100;

    private const string TwoTracks = "\\track \"A\" :4 0.6 0.6 0.6 0.6 | \\track \"B\" :4 2.6 2.6 2.6 2.6 |";
    private const string Drums = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 r r r |";

    [Fact]
    public void AMutedAndASoloedTrackOfTheFile_StartThatWayInTheMixer()
    {
        var score = TestSongs.FromAlphaTex(TwoTracks);
        score.Tracks[0].PlaybackInfo.IsMute = true;
        score.Tracks[1].PlaybackInfo.IsSolo = true;

        var mixer = new TrackMixer(score);

        Assert.True(mixer.IsMuted(0));
        Assert.True(mixer.IsSoloed(1));
        Assert.Equal([0], mixer.SilentTracks());

        mixer.SetMuted(0, false);
        mixer.SetSoloed(1, false);
        Assert.Empty(mixer.SilentTracks());
        Assert.True(score.Tracks[0].PlaybackInfo.IsMute, "the file's own state stays");
    }

    [Fact]
    public void ThePadOfADrumTrackThatTheFileMutes_SoundsAfterUnmute()
    {
        var score = TestSongs.FromAlphaTex(Drums);
        score.Tracks[0].PlaybackInfo.IsMute = true;
        using var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        using var transport = new EditorTransport(screen);
        Assert.Null(transport.PadSound(Snare));

        screen.Mixer.SetMuted(0, false);

        Assert.NotNull(transport.PadSound(Snare));
    }

    [Fact]
    public void DuplicateTrack_CopiesTheKeyswitchMap()
    {
        var score = TestSongs.FromAlphaTex(TwoTracks);
        Assert.True(KeyswitchMap.TryParse("Palm mute=C1", Lead, out var map, out _));
        KeyswitchMaps.Set(score.Tracks[0], map);

        Assert.True(new DuplicateTrackCommand(0).Apply(score).Success);

        Assert.Equal(Lead, KeyswitchMaps.LeadTicksOf(score.Tracks[1]));
        KeyswitchMaps.Set(score.Tracks[1], null);
        Assert.Equal(Lead, KeyswitchMaps.LeadTicksOf(score.Tracks[0]));
    }
}
