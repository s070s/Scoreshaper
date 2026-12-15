using GuitarProWizard.Core.Playback;
using Melanchall.DryWetMidi.Common;
using Xunit.Abstractions;
using Dry = Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.Playback;

/// <summary>The sound proof tool (SS-REL-260-SOUND-PROBE): the app's MIDI messages are captured at its output, read as notes and, as a played MIDI file, rendered for levels.</summary>
public sealed class SoundProbeTests(ITestOutputHelper output)
{
    private const int TicksPerQuarter = 480;
    private const int OrganProgram = 19;
    private const double WithinMilliseconds = 10;

    /// <summary>At 120 a quarter is 500 ms. Each note: (key, velocity, start in ms, length in ms).</summary>
    private static byte[] MidiOf(int program, params (int Key, int Velocity, int Start, int Length)[] notes)
    {
        var timed = new List<(long Tick, Dry.MidiEvent Event)> { (0, new Dry.ProgramChangeEvent((SevenBitNumber)program)) };
        foreach (var (key, velocity, start, length) in notes)
        {
            timed.Add((start * 960L / 1000, new Dry.NoteOnEvent((SevenBitNumber)key, (SevenBitNumber)velocity)));
            timed.Add(((start + length) * 960L / 1000, new Dry.NoteOffEvent((SevenBitNumber)key, (SevenBitNumber)0)));
        }

        var chunk = new Dry.TrackChunk();
        long last = 0;
        foreach (var (tick, midiEvent) in timed.OrderBy(entry => entry.Tick))
        {
            midiEvent.DeltaTime = tick - last;
            last = tick;
            chunk.Events.Add(midiEvent);
        }

        using var stream = new MemoryStream();
        new Dry.MidiFile(chunk) { TimeDivision = new Dry.TicksPerQuarterNoteTimeDivision(TicksPerQuarter) }.Write(stream);
        return stream.ToArray();
    }

    [Fact]
    public void Probe_ReadsKeyVelocityAndLengthOfEveryNoteTheEngineSent()
    {
        var probe = new SoundProbe();
        var engine = new PlaybackEngine(probe, probe);
        var song = SoundTimeline.From(MidiOf(OrganProgram, (60, 100, 0, 400), (64, 60, 1000, 400), (67, 110, 2000, 600)));

        probe.PlayToEnd(engine, song);

        var notes = probe.Notes();
        Assert.Equal([60, 64, 67], notes.Select(note => note.Key));
        Assert.Equal([100, 60, 110], notes.Select(note => note.Velocity));
        double[] written = [400, 400, 600];
        for (int index = 0; index < notes.Count; index++)
        {
            Assert.InRange(notes[index].LengthMilliseconds!.Value, written[index] - WithinMilliseconds, written[index] + WithinMilliseconds);
        }

        Assert.Equal(0, probe.HangingNotes());
        output.WriteLine("PROBE engine capture: lengths " + string.Join(", ", notes.Select(note => $"{note.LengthMilliseconds:0.#} ms")) + " for written 400, 400, 600");
    }

    [Fact]
    public void Probe_ReplayOfAMidiFileAsKeyboardInput_SoundsTheSameNotesThroughTheLiveKeyPlayer()
    {
        var probe = new SoundProbe();
        var keys = new LiveKeyPlayer(probe, () => false);
        var voice = new LiveVoice(Channel: 2, Program: OrganProgram, IsDrums: false);

        probe.ReplayAsKeyboard(MidiOf(OrganProgram, (60, 90, 0, 700), (64, 70, 200, 700)), keys, voice);

        var notes = probe.Notes();
        Assert.Equal([60, 64], notes.Select(note => note.Key));
        Assert.Equal([90, 70], notes.Select(note => note.Velocity));
        Assert.All(notes, note => Assert.Equal(2, note.Channel));
        Assert.Equal(700, notes[0].LengthMilliseconds!.Value, 1);
        Assert.Equal(700, notes[1].LengthMilliseconds!.Value, 1);
        Assert.Equal(200, notes[1].StartMilliseconds - notes[0].StartMilliseconds, 1);
        output.WriteLine($"PROBE replay: {notes.Count} notes, lengths {notes[0].LengthMilliseconds:0.#} and {notes[1].LengthMilliseconds:0.#} ms for written 700 and 700");
    }

    [Fact]
    public void Probe_PlayedMidi_HoldsTheSameNotesAsTheCapture_ForTheRender()
    {
        var probe = new SoundProbe();
        var engine = new PlaybackEngine(probe, probe);
        // The third note is held for 4000 ms in the song and stopped at 2600 ms: the render has a silence after that Stop.
        var song = SoundTimeline.From(MidiOf(OrganProgram, (60, 100, 0, 400), (64, 60, 1000, 400), (67, 110, 2000, 4000)));
        engine.Play(song, 0);
        probe.Advance(2600, engine);
        engine.Stop();
        probe.Advance(1400, engine);

        string path = probe.WritePlayedMidi("probe-sample", endMilliseconds: probe.Milliseconds);

        var inFile = SoundProbe.NotesOfFile(File.ReadAllBytes(path));
        var captured = probe.Notes();
        Assert.Equal(captured.Select(note => note.Key), inFile.Select(note => note.Key));
        Assert.Equal(captured.Select(note => (long)Math.Round(note.LengthMilliseconds!.Value)), inFile.Select(note => note.LengthTicks));
        Assert.Equal(0, probe.HangingNotes());
        output.WriteLine("PROBE played MIDI written: " + path);
    }
}
