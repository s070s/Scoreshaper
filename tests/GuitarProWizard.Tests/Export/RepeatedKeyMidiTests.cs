using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Playback;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Export;

/// <summary>Notes of one pitch share one MIDI key: a moved note must not be ended by another note's note-off.</summary>
public class RepeatedKeyMidiTests
{
    private static Score Tex(string bars) => TestSongs.FromAlphaTex("\\title \"T\" . " + bars);

    private const string Riff = ":8 5.6 5.6 5.6 5.6 5.6 5.6 5.6 5.6 |";
    private const string FourEighths = ":8 5.6 5.6 5.6 5.6 r r r r |";
    private const int ShortestHeardTicks = 400;

    private static List<SelectedItem> Beats(int first, int count) => [.. Enumerable.Range(first, count).Select(beat => new SelectedItem(Beat(0, beat), null))];

    private static (long Start, long End)[] Sounds(Score score) =>
        [.. SoundProbe.NotesOfFile(MidiWriter.ToBytes(score)).Select(note => (note.StartTicks, note.StartTicks + note.LengthTicks))];

    /// <summary>The MIDI file of the song sent to the probe, one tick as one millisecond.</summary>
    private static SoundProbe Probe(Score score)
    {
        var probe = new SoundProbe();
        using var stream = new MemoryStream(MidiWriter.ToBytes(score));
        foreach (var timed in MidiFile.Read(stream).GetTimedEvents())
        {
            probe.Milliseconds = timed.Time;
            if (timed.Event is NoteOnEvent on)
            {
                probe.Send(0x90 | on.Channel | (on.NoteNumber << 8) | (on.Velocity << 16));
            }
            else if (timed.Event is NoteOffEvent off)
            {
                probe.Send(0x80 | off.Channel | (off.NoteNumber << 8));
            }
        }

        return probe;
    }

    private static void Set(Score score, int noteNumber, NotePerformance values) =>
        NotePerformances.Set(ScoreFacts.AllNotes(score).ElementAt(noteNumber), values);

    [Theory]
    [InlineData(FourEighths, false)]
    [InlineData(FourEighths, true)]
    [InlineData(":8 0.6 0.5 0.5 0.6 r r r r |", false)]
    public void Swing_ARepeatedPitchKeepsEveryNote(string song, bool hasVelocities)
    {
        var score = Tex(song);
        foreach (var note in ScoreFacts.AllNotes(score).Where(_ => hasVelocities))
        {
            NotePerformances.Set(note, new NotePerformance(Velocity: 90));
        }

        Assert.True(new SwingCommand(Beats(0, 4), SwingUnit.Eighth, 66).Apply(score).Success);

        Assert.Equal([(0L, 480L), (633L, 960L), (960L, 1440L), (1593L, 2073L)], Sounds(score));
    }

    [Theory]
    [InlineData(0, 8)]
    [InlineData(1, 3)]
    public void Humanize_ARiffOnOnePitch_NoNoteIsCutShort(int first, int count)
    {
        foreach (int seed in Enumerable.Range(0, 10))
        {
            var score = Tex(Riff);
            Assert.True(new HumanizeCommand(Beats(first, count), 0, 15, 20, seed).Apply(score).Success);

            var heard = Probe(score).NotesAsTheSynthHearsThem();

            Assert.Equal(8, heard.Count);
            Assert.All(heard, note => Assert.True(note.LengthMilliseconds >= ShortestHeardTicks, $"seed {seed}: {note}"));
        }
    }

    [Fact]
    public void Humanize_AUnisonInAChordKeepsBothNotesLong()
    {
        var score = Tex(":8 (5.6 0.5) r r r r r r r |");
        Assert.True(new HumanizeCommand(Beats(0, 1), 0, 15, 20, 3).Apply(score).Success);

        var sounds = Sounds(score);

        Assert.Equal(2, sounds.Length);
        Assert.All(sounds, sound => Assert.True(sound.End - sound.Start >= ShortestHeardTicks));
    }

    [Fact]
    public void LetRingAndATie_KeepTheirLengthsBesideTheSamePitch()
    {
        var ringing = Tex(":4 5.6{lr} 0.5 r r |");
        Set(ringing, 1, new NotePerformance(OffsetTicks: 10));
        Assert.Contains(Sounds(ringing), sound => sound.Start == 0 && sound.End == 1920);

        var tied = Tex(":4 5.6 -.6 5.6 r |");
        Set(tied, 2, new NotePerformance(Velocity: 90));
        Assert.Equal([(0L, 1920L), (1920L, 2880L)], Sounds(tied));
    }

    [Fact]
    public void TwoNotesMovedToOneTick_NoNoteStaysOn()
    {
        var score = Tex(FourEighths);
        Set(score, 1, new NotePerformance(OffsetTicks: -480));

        var probe = Probe(score);

        Assert.Equal(0, probe.HangingNotes());
        Assert.Equal([480, 480], probe.NotesAsTheSynthHearsThem().Take(2).Select(note => (int)(note.LengthMilliseconds ?? 0)));
    }

    [Fact]
    public void TwoVoicesOnOnePitch_EveryNoteKeepsItsOwnEnd()
    {
        var score = Tex("\\voice :4 r 5.6 r r | \\voice :1 0.5 |");
        foreach (var note in ScoreFacts.AllNotes(score))
        {
            bool isQuarter = note.Beat.Duration == Duration.Quarter;
            NotePerformances.Set(note, new NotePerformance(Velocity: isQuarter ? 80 : 100, LengthTicks: isQuarter ? 1920 : null));
        }

        // The file cannot say which of the two note-offs is whose, so the ticks they stand on are what counts.
        using var stream = new MemoryStream(MidiWriter.ToBytes(score));
        Assert.Equal([2880L, 3840L], MidiFile.Read(stream).GetTimedEvents().Where(timed => timed.Event is NoteOffEvent).Select(timed => timed.Time).Order());
    }

    /// <summary>The bytes of alphaTab's MIDI file of the song, written through the given handler.</summary>
    private static byte[] MidiThrough(Score score, Func<AlphaTab.Midi.MidiFile, AlphaTab.Midi.IMidiFileHandler> handlerFor)
    {
        var file = new AlphaTab.Midi.MidiFile { Format = AlphaTab.Midi.MidiFileFormat.MultiTrack };
        new AlphaTab.Midi.MidiFileGenerator(score, ScoreReader.CreateAlphaTabSettings(), handlerFor(file)).Generate();
        return AlphaTabBytes.ToArray(file.ToBinary());
    }

    [Fact]
    public void WithoutExactValues_OurHandlerWritesTheSameBytesAsAlphaTabs()
    {
        var score = Tex("\\track \"A\" :4 (0.6 2.5) 3.6{b (0 4)} 5.6{tp 8} -.6 | 3.6{gr} 5.6 5.6 r r | \\track \"B\" :8 5.6 5.6 7.6 7.6 r r r r | :1 (0.6 2.5) |");
        // The handler is internal, so it is made by its name.
        var ours = typeof(MidiWriter).Assembly.GetType("GuitarProWizard.Core.Export.PairedNotesHandler", throwOnError: true)!;

        byte[] throughOurs = MidiThrough(score, file => (AlphaTab.Midi.IMidiFileHandler)Activator.CreateInstance(ours, file)!);
        byte[] throughAlphaTab = MidiThrough(score, file => new AlphaTab.Midi.AlphaSynthMidiFileHandler(file, true));

        Assert.Equal(throughAlphaTab, throughOurs);
    }
}
