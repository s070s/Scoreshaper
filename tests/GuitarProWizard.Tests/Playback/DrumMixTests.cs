using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;
using Melanchall.DryWetMidi.Common;
using Dry = Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.Playback;

/// <summary>
/// All drum tracks share the drum channel with the metronome: the channel stays at full and each drum track's own volume is worked into its hits, in the player
/// and in the audio export.
/// </summary>
public sealed class DrumMixTests
{
    private const int Drums = 9;
    private const int Kick = 36;
    private const int Snare = 38;
    private const int Crash = 49;
    private const int Click = 76;
    private const int HitVelocity = 100;
    private const int Quarter = 480;

    private static Dry.ControlChangeEvent Control(int controller, int value, int channel = Drums) =>
        new((SevenBitNumber)controller, (SevenBitNumber)value) { Channel = (FourBitNumber)channel };

    private static Dry.NoteOnEvent On(int key, int channel = Drums) => new((SevenBitNumber)key, (SevenBitNumber)HitVelocity) { Channel = (FourBitNumber)channel };

    private static Dry.NoteOffEvent Off(int key, int channel = Drums) => new((SevenBitNumber)key, (SevenBitNumber)0) { Channel = (FourBitNumber)channel };

    private static Dry.TrackChunk Chunk(params (long Tick, Dry.MidiEvent Event)[] events)
    {
        var chunk = new Dry.TrackChunk();
        long previous = 0;
        foreach (var (tick, midiEvent) in events)
        {
            midiEvent.DeltaTime = tick - previous;
            previous = tick;
            chunk.Events.Add(midiEvent);
        }

        return chunk;
    }

    /// <summary>The tracks behind an empty first chunk, as the MIDI writer lays them out: track 1 is chunk 1. At 120 a quarter is 500 ms.</summary>
    private static SoundTimeline Song(params Dry.TrackChunk[] tracks)
    {
        using var stream = new MemoryStream();
        new Dry.MidiFile([new Dry.TrackChunk(), .. tracks]) { TimeDivision = new Dry.TicksPerQuarterNoteTimeDivision(Quarter) }.Write(stream);
        return SoundTimeline.From(stream.ToArray());
    }

    /// <summary>A drum track with a volume, a pan and one hit after a quarter note.</summary>
    private static Dry.TrackChunk DrumTrack(int volume, int pan, int key) =>
        Chunk((0, Control(7, volume)), (0, Control(10, pan)), (Quarter, On(key)), (Quarter * 2, Off(key)));

    private static SoundTimeline TwoKits(int first, int second) => Song(DrumTrack(first, 10, Kick), DrumTrack(second, 100, Snare));

    private static (int Kind, int Channel, int Data1, int Data2) Parts(int packed) => (packed & 0xF0, packed & 0x0F, (packed >> 8) & 0x7F, (packed >> 16) & 0x7F);

    private static List<(int Key, int Velocity)> Hits(IEnumerable<int> messages) =>
        [.. messages.Select(Parts).Where(part => part.Kind == 0x90 && part.Data2 > 0).Select(part => (part.Data1, part.Data2))];

    private static List<int> Values(IEnumerable<int> messages, int controller, int channel = Drums) =>
        [.. messages.Select(Parts).Where(part => part.Kind == 0xB0 && part.Channel == channel && part.Data1 == controller).Select(part => part.Data2)];

    private static List<int> Exported(SoundTimeline song, int[]? silent = null, CountIn? countIn = null) =>
        [.. AudioRender.MessagesOf(new PlayStart(song, 0, silent ?? [], CountIn: countIn)).Select(message => message.Packed)];

    private sealed class Rig : ISoundOutput, IPlaybackClock
    {
        public Rig() => Engine = new PlaybackEngine(this, this);

        public PlaybackEngine Engine { get; }

        public List<int> Sent { get; } = [];

        public double Milliseconds { get; set; }

        public void Send(int message) => Sent.Add(message);

        /// <summary>Plays on in small steps, so no hit comes too late, up to the song time.</summary>
        public void PlayTo(double songMilliseconds)
        {
            while (Milliseconds < PlaybackEngine.LeadMilliseconds + songMilliseconds)
            {
                Milliseconds += 10;
                Engine.Pump();
            }
        }
    }

    private static List<int> Played(SoundTimeline song, int[]? silent = null, double to = 3000)
    {
        var rig = new Rig();
        rig.Engine.SetSilentChunks(silent ?? []);
        rig.Engine.Play(song, 0);
        rig.PlayTo(to);
        return rig.Sent;
    }

    [Theory]
    [InlineData(100, 79)]
    [InlineData(50, 39)]
    public void WithClicks_TheDrumVolumeMakesTheDrumsQuieter_AndLeavesTheClickAndTheChannelAlone(int volume, int expected)
    {
        var song = Song(DrumTrack(volume, 64, Kick)).With([SoundEvent.Of(0, ClickTrack.ClickChunk, SoundEvent.NoteOnKind, Drums, Click, 85)]);

        foreach (var sent in new[] { Played(song), Exported(song) })
        {
            Assert.Equal([(Click, 85), (Kick, expected)], Hits(sent));
            Assert.All(Values(sent, 7), value => Assert.Equal(127, value));
            Assert.NotEmpty(Values(sent, 7));
        }
    }

    [Fact]
    public void AtVolume0_TheHitsAreLeftOutWithTheirEnds()
    {
        foreach (var sent in new[] { Played(TwoKits(0, 127)), Exported(TwoKits(0, 127)) })
        {
            Assert.Equal([(Snare, HitVelocity)], Hits(sent));
            Assert.DoesNotContain(sent.Select(Parts), part => part.Kind == 0x80 && part.Data1 == Kick);
        }

        Assert.Equal([(Kick, HitVelocity)], Hits(Played(TwoKits(127, 0))));
        Assert.Equal([(Kick, HitVelocity)], Hits(Exported(TwoKits(127, 0))));
    }

    [Fact]
    public void ALiveMoveOfOneSlider_ChangesOnlyThatTracksHits()
    {
        var rig = new Rig();
        rig.Engine.Play(TwoKits(127, 127), 0);
        rig.PlayTo(100);

        rig.Engine.SetChannelController(Drums, 7, 64, chunk: 2);
        rig.PlayTo(3000);

        Assert.Equal([(Kick, HitVelocity), (Snare, 50)], Hits(rig.Sent));
        Assert.All(Values(rig.Sent, 7), value => Assert.Equal(127, value));
    }

    [Fact]
    public void ThePanIsThatOfTheLastDrumTrackThatIsHeard_AlsoAfterAMute()
    {
        Assert.Equal([100], Values(Played(TwoKits(127, 127)), 10));
        Assert.Equal([10], Values(Exported(TwoKits(127, 127), [2]), 10));
        var rig = new Rig();
        rig.Engine.Play(TwoKits(127, 127), 0);
        rig.PlayTo(100);
        rig.Sent.Clear();

        rig.Engine.SetSilentChunks([2]);

        Assert.Equal([10], Values(rig.Sent, 10));
    }

    [Fact]
    public void AHitWithAFadeIn_GetsTheHighestVolumeItReaches_AndAHitInSilenceIsNotSent()
    {
        var song = Song(Chunk(
            (0, Control(7, 0)), (0, On(Kick)), (Quarter, Off(Kick)),
            (Quarter * 2, On(Crash)), (Quarter * 3, Control(7, 104)), (Quarter * 4, Off(Crash)), (Quarter * 4, Control(7, 127)),
            (Quarter * 5, On(Snare)), (Quarter * 6, Off(Snare))));

        foreach (var sent in new[] { Played(song, to: 4000), Exported(song) })
        {
            Assert.Equal([(Crash, 82), (Snare, HitVelocity)], Hits(sent));
        }
    }

    [Theory]
    [InlineData(127, true)]
    [InlineData(0, false)]
    public void TheEndOfAHitThatWasLeftOut_NeverEndsTheHitOfAnotherTrack(int secondVolume, bool isMuted)
    {
        var song = Song(
            Chunk((0, Control(7, 127)), (0, On(Crash)), (Quarter * 4, Off(Crash))),
            Chunk((0, Control(7, secondVolume)), (Quarter, On(Crash)), (Quarter + 240, Off(Crash))));
        int[] silent = isMuted ? [2] : [];

        foreach (var sent in new[] { Played(song, silent), Exported(song, silent) })
        {
            var notes = sent.Select(Parts).Where(part => part.Kind is 0x80 or 0x90).Select(part => part.Kind);
            Assert.Equal([0x90, 0x80], notes);
        }
    }

    [Fact]
    public void AGuitarThatIsUnmutedWhilePlaying_HasItsInstrumentAndVolume()
    {
        var song = Song(DrumTrack(127, 64, Kick), Chunk((0, Control(7, 90, 0)), (0, Control(10, 20, 0)), (Quarter, On(60, 0)), (Quarter * 2, Off(60, 0))));

        var sent = Played(song, [2]);

        Assert.Equal([90], Values(sent, 7, 0));
        Assert.Equal([20], Values(sent, 10, 0));
    }
}
