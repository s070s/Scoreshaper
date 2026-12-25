using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Tracks of an old Guitar Pro song that share a MIDI channel: each has its own sound, volume, pan, mute and solo.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OldTrackSettingsTests
{
    private const byte DrumFlag = 0x01;
    private const byte SoloFlag = 0x10;
    private const byte MuteFlag = 0x20;
    private const int DrumChannel = 10;
    private const int Piano = 0;

    private static byte[] SongOf(int version, TestNote note, params TestTrack[] tracks)
    {
        var beat = new TestBeat { Notes = [note] };
        var bar = tracks.Select(_ => new[] { beat }).ToArray();
        return new OldSongBuilder { Version = version, Tracks = tracks }.Build(bar);
    }

    private static List<(bool Mute, bool Solo)> MarksOf(Score score) =>
        [.. score.Tracks.Select(track => (track.PlaybackInfo.IsMute, track.PlaybackInfo.IsSolo))];

    private static (double Volume, double Pan, double Program) SettingsOf(Track track) =>
        (track.PlaybackInfo.Volume, track.PlaybackInfo.Balance, track.PlaybackInfo.Program);

    /// <summary>The sound, volume and pan messages of the MIDI track with this name.</summary>
    private static List<string> MidiSettingsOf(Score score, string name)
    {
        var chunk = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTrackChunks()
            .First(candidate => candidate.Events.OfType<SequenceTrackNameEvent>().Any(text => text.Text == name));
        return [.. chunk.Events.Where(item => item is ProgramChangeEvent or ControlChangeEvent).Select(item => item.ToString()!)];
    }

    private static EditorScreen Open(Score score) => new(new EditorSong(score, "", SongPlace.New, [], []));

    [Theory]
    [InlineData(300)]
    [InlineData(406)]
    [InlineData(500)]
    [InlineData(510)]
    public void TracksOnOneChannel_KeepTheirOwnMuteAndSolo_AlsoInTheGuitarProSave(int version)
    {
        byte[] bytes = SongOf(version, new TestNote(1, 3),
            new TestTrack("One", MuteFlag) { Channel = 1 }, new TestTrack("Two", SoloFlag) { Channel = 1 }, new TestTrack("Three") { Channel = 1 });

        var score = ScoreReader.Load(bytes);

        Assert.Equal([(true, false), (false, true), (false, false)], MarksOf(score));
        Assert.Equal(MarksOf(score), MarksOf(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void TwoGuitarsOnOneChannel_AChangeOfSoundVolumeAndPanOfOne_LeavesTheOtherAsItWas()
    {
        var score = ScoreReader.Load(SongOf(500, new TestNote(1, 3), new TestTrack("One") { Channel = 1 }, new TestTrack("Two") { Channel = 1 }));
        var (one, two) = (score.Tracks[0], score.Tracks[1]);
        var oneBefore = SettingsOf(one);
        var twoBefore = SettingsOf(two);
        var twoInPlayback = MidiSettingsOf(score, "Two");
        var screen = Open(score);

        Assert.True(screen.Apply(new SetTrackVolumeCommand(screen.Mixer, 0, 50)).Success);
        Assert.True(screen.Apply(new SetTrackPanCommand(screen.Mixer, 0, -100)).Success);
        Assert.True(screen.Apply(new ChangeSoundCommand(0, Piano)).Success);

        Assert.NotEqual((int)one.PlaybackInfo.PrimaryChannel, (int)two.PlaybackInfo.PrimaryChannel);
        Assert.Equal(twoBefore, SettingsOf(two));
        Assert.Equal(twoInPlayback, MidiSettingsOf(score, "Two"));
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal(twoBefore, SettingsOf(reopened.Tracks[1]));
        Assert.Equal(SettingsOf(one), SettingsOf(reopened.Tracks[0]));
        Assert.DoesNotContain(GuitarProSounds.ChangedParts(score, reopened), part => part.Contains("Two", StringComparison.Ordinal));

        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);
        Assert.Equal(oneBefore, SettingsOf(one));
        Assert.Equal(twoBefore, SettingsOf(two));
    }

    [Fact]
    public void TwoDrumTracksOnTheDrumChannel_AChangeOfVolumeAndPanOfOne_LeavesTheOtherAsItWas()
    {
        var score = ScoreReader.Load(SongOf(500, new TestNote(1, 36),
            new TestTrack("One", DrumFlag) { Channel = DrumChannel }, new TestTrack("Two", DrumFlag) { Channel = DrumChannel }));
        var (one, two) = (score.Tracks[0], score.Tracks[1]);
        var oneBefore = SettingsOf(one);
        var twoBefore = SettingsOf(two);
        var screen = Open(score);

        Assert.True(screen.Apply(new SetTrackVolumeCommand(screen.Mixer, 0, 50)).Success);
        Assert.True(screen.Apply(new SetTrackPanCommand(screen.Mixer, 0, -100)).Success);

        Assert.Equal(twoBefore, SettingsOf(two));
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal(twoBefore, SettingsOf(reopened.Tracks[1]));
        Assert.Equal(SettingsOf(one), SettingsOf(reopened.Tracks[0]));

        Assert.True(screen.Undo().Success);
        Assert.True(screen.Undo().Success);
        Assert.Equal(oneBefore, SettingsOf(one));
        Assert.Equal(twoBefore, SettingsOf(two));
    }
}
