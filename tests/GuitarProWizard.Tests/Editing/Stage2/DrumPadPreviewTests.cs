using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Common;
using Melanchall.DryWetMidi.Core;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>Hearing a drum pad on a click (E2-0155, E2-0157..E2-0159): the drum once, at the beat's velocity and the track's volume, silent on a muted track.</summary>
[Collection(AlphaTabCollection.Name)]
public class DrumPadPreviewTests
{
    private const string Song = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 r r r |";
    private const int Snare = 38;
    private const int DrumChannel = 9;
    private const int VolumeController = 7;
    private const int FullChannelVolume = 127;
    private const int QuietTrackVolume = 4;
    private const int UsualLoudness = 90;

    // At full volume a pad sounds the loudness of the hit; a lower track volume is taken off the velocity.
    private static EditorScreen Open()
    {
        var score = TestSongs.FromAlphaTex(Song);
        score.Tracks[0].PlaybackInfo.Volume = 16;
        return new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
    }

    private static List<MidiEvent> EventsOf(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return [.. MidiFile.Read(stream).GetTrackChunks().SelectMany(chunk => chunk.Events)];
    }

    [Fact]
    public void APadClick_PlaysTheDrumOnceOnTheDrumChannel_AtTheBeatsVelocity()
    {
        using var screen = Open();
        using var transport = new EditorTransport(screen);
        var hit = screen.Cursor.CurrentBeat!.Notes[0];
        hit.Dynamics = DynamicValue.FFF;

        var on = EventsOf(transport.PadSound(Snare)!).OfType<NoteOnEvent>().Single();

        Assert.Equal(Snare, (int)on.NoteNumber);
        Assert.Equal(DrumChannel, (int)on.Channel);
        Assert.Equal(NoteFilter.VelocityOf(hit), (int)on.Velocity);
    }

    [Fact]
    public void APadClick_OnABeatWithoutHits_PlaysAtTheUsualLoudness()
    {
        using var screen = Open();
        using var transport = new EditorTransport(screen);
        screen.Cursor.NextBeat();

        var on = EventsOf(transport.PadSound(Snare)!).OfType<NoteOnEvent>().Single();

        Assert.Equal(UsualLoudness, (int)on.Velocity);
    }

    [Fact]
    public void ThePadVelocity_HoldsTheTracksVolume_AsTheSongsMidiGivesIt_AndTheChannelIsAtFull()
    {
        using var screen = Open();
        using var transport = new EditorTransport(screen);
        screen.Score.Tracks[0].PlaybackInfo.Volume = QuietTrackVolume;
        // A beat without hits, so the pad has the usual loudness.
        screen.Cursor.NextBeat();

        var events = EventsOf(transport.PadSound(Snare)!);
        int channelVolume = events.OfType<ControlChangeEvent>().Single(change => change.ControlNumber == VolumeController).ControlValue;
        int velocity = events.OfType<NoteOnEvent>().Single().Velocity;
        int song = EventsOf(MidiWriter.ToBytes(screen.Score, out _)).OfType<ControlChangeEvent>()
            .First(change => change.ControlNumber == VolumeController && change.Channel == (FourBitNumber)DrumChannel).ControlValue;

        Assert.Equal(FullChannelVolume, channelVolume);
        Assert.Equal((int)Math.Round(UsualLoudness * song / (double)FullChannelVolume, MidpointRounding.AwayFromZero), velocity);
    }

    [Fact]
    public void AMutedTrack_IsSilent_AndTheMixerDecides()
    {
        using var screen = Open();
        using var transport = new EditorTransport(screen);
        Assert.NotNull(transport.PadSound(Snare));

        screen.Mixer.SetMuted(0, true);
        Assert.Null(transport.PadSound(Snare));

        // A mute of the file is taken over when the song is opened; after that the mixer alone says (TrackMixerFileStateTests).
        screen.Mixer.SetMuted(0, false);
        Assert.NotNull(transport.PadSound(Snare));
    }

    [Fact]
    public void ThePreviewSetting_SwitchesThePadSoundOff()
    {
        using var screen = Open();
        using var transport = new EditorTransport(screen) { HearsEntries = false };

        Assert.Null(transport.PadSound(Snare));
    }
}
