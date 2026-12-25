using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;
using Melanchall.DryWetMidi.Common;
using MeltySynth;
using Dry = Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.Playback;

/// <summary>Two notes of one pitch that sound together on a channel: the synth ends both at one note-off, so the first end is held back.</summary>
public sealed class SameKeyNoteTests(SampledEngineTests.BankFixture fixture) : IClassFixture<SampledEngineTests.BankFixture>
{
    private const int Key = 64;
    private const int Organ = 19;

    private readonly SoundFont bank = fixture.Bank;

    /// <summary>At 120 a quarter is 480 ticks and 500 ms: a note over two quarters and a short one of the same pitch from the second eighth.</summary>
    private static SoundTimeline LongAndShort() => TimelineOf(
        (0, new Dry.ProgramChangeEvent((SevenBitNumber)Organ)),
        (0, On(Key)), (240, On(Key)), (480, Off(Key)), (1920, Off(Key)));

    private static Dry.NoteOnEvent On(int key) => new((SevenBitNumber)key, (SevenBitNumber)100);

    private static Dry.NoteOffEvent Off(int key) => new((SevenBitNumber)key, (SevenBitNumber)0);

    private static SoundTimeline TimelineOf(params (long Tick, Dry.MidiEvent Event)[] events)
    {
        var chunk = new Dry.TrackChunk();
        long previous = 0;
        foreach (var (tick, midiEvent) in events)
        {
            midiEvent.DeltaTime = tick - previous;
            previous = tick;
            chunk.Events.Add(midiEvent);
        }

        using var stream = new MemoryStream();
        new Dry.MidiFile(chunk) { TimeDivision = new Dry.TicksPerQuarterNoteTimeDivision(480) }.Write(stream);
        return SoundTimeline.From(stream.ToArray());
    }

    private static (PlaybackEngine Engine, HandClock Clock, NoteList Output) Playing(SoundTimeline song)
    {
        var clock = new HandClock();
        var output = new NoteList();
        var engine = new PlaybackEngine(output, clock);
        engine.Play(song, 0);
        return (engine, clock, output);
    }

    private static void PumpTo(PlaybackEngine engine, HandClock clock, double songMilliseconds)
    {
        clock.Milliseconds = PlaybackEngine.LeadMilliseconds + songMilliseconds;
        engine.Pump();
    }

    [Fact]
    public void TheShortNotesEnd_SendsNoNoteOff_AndTheLongNotesEndSendsTwo()
    {
        var (engine, clock, output) = Playing(LongAndShort());

        PumpTo(engine, clock, 150);
        PumpTo(engine, clock, 350);
        PumpTo(engine, clock, 700);
        Assert.Equal(["on", "on"], output.Words);

        PumpTo(engine, clock, 2100);
        Assert.Equal(["on", "on", "off", "off"], output.Words);
    }

    [Fact]
    public void ANewStrokeWhileAnEndIsHeld_SendsTheHeldOneJustBeforeIt()
    {
        var song = TimelineOf((0, On(Key)), (240, On(Key)), (480, Off(Key)), (720, On(Key)), (960, Off(Key)), (1920, Off(Key)));
        var (engine, clock, output) = Playing(song);

        PumpTo(engine, clock, 100);
        PumpTo(engine, clock, 300);
        PumpTo(engine, clock, 600);
        PumpTo(engine, clock, 800);

        Assert.Equal(["on", "on", "off", "on"], output.Words);
        PumpTo(engine, clock, 2100);
        Assert.Equal(["on", "on", "off", "on", "off", "off"], output.Words);
    }

    [Fact]
    public void Stop_EndsTheHeldNotesToo()
    {
        var (engine, clock, output) = Playing(LongAndShort());
        PumpTo(engine, clock, 100);
        PumpTo(engine, clock, 350);
        PumpTo(engine, clock, 700);

        engine.Stop();

        Assert.Equal(["on", "on", "off", "off"], output.Words);
    }

    [Fact]
    public void TheAudioExportSendsTheSameMessages()
    {
        var messages = AudioRender.MessagesOf(new PlayStart(LongAndShort(), 0, []));

        var notes = messages.Where(message => (message.Packed & 0xF0) is 0x80 or 0x90).Select(message => (message.Packed & 0xF0, Math.Round(message.Milliseconds)));

        Assert.Equal([(0x90, 0.0), (0x90, 250.0), (0x80, 2000.0), (0x80, 2000.0)], notes);
    }

    [Fact]
    public void TheLongNoteIsStillHeardAfterTheShortOnesEnd()
    {
        var start = new PlayStart(LongAndShort(), 0, []);

        var sound = AudioRender.Render(bank, AudioRender.MessagesOf(start), AudioRender.SongMillisecondsOf(start), null, CancellationToken.None);

        var held = sound.Left.AsSpan(sound.SampleRate, sound.SampleRate / 2);
        float loudest = 0;
        foreach (float sample in held)
        {
            loudest = Math.Max(loudest, Math.Abs(sample));
        }

        Assert.True(loudest > 0.01f, $"loudest sample between 1.0 and 1.5 s: {loudest}");
    }

    private sealed class HandClock : IPlaybackClock
    {
        public double Milliseconds { get; set; }
    }

    private sealed class NoteList : ISoundOutput
    {
        public List<string> Words { get; } = [];

        public void Send(int message)
        {
            if ((message & 0xF0) is 0x80 or 0x90)
            {
                Words.Add((message & 0xF0) == 0x90 ? "on" : "off");
            }
        }
    }
}
