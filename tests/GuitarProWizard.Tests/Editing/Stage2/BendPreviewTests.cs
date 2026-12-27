using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>Hearing a bend once when it is applied (E2-0475): the note plays with its bend as pitch-wheel events when "hear entered notes" is on.</summary>
[Collection(AlphaTabCollection.Name)]
public class BendPreviewTests
{
    private const string Song = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | :4 5.6 6.6 7.6 8.6 |";
    private const int WheelCentre = 8192;
    private const int SecondBar = 1;
    private const int ThirdBeat = 2;

    private static Beat BeatAt(Score score, int bar, int beat) => score.Tracks[GuitarTrack].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static List<MidiEvent> EventsOf(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return [.. MidiFile.Read(stream).GetTrackChunks().SelectMany(chunk => chunk.Events)];
    }

    private static Score Bent(Score score, int beat, GuitarBendKind kind)
    {
        var command = new GuitarBendCommand([Beat(GuitarTrack, 0, beat)], new GuitarBendSettings(kind, 4));
        Assert.True(command.Apply(score).Success);
        return score;
    }

    private static List<int> WheelOf(List<MidiEvent> events) => [.. events.OfType<PitchBendEvent>().Select(bend => (int)bend.PitchValue)];

    /// <summary>The tick of the only note-off; the file can hold one chunk per channel, each with its own time.</summary>
    private static long EndOfNote(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        foreach (var chunk in MidiFile.Read(stream).GetTrackChunks())
        {
            long time = 0;
            foreach (var midiEvent in chunk.Events)
            {
                time += midiEvent.DeltaTime;
                if (midiEvent is NoteOffEvent)
                {
                    return time;
                }
            }
        }

        return -1;
    }

    private static Score BentSong(int bar, int beat)
    {
        var score = TestSongs.FromAlphaTex(Song);
        Assert.True(new GuitarBendCommand([Beat(GuitarTrack, bar, beat)], GuitarBendSettings.Default).Apply(score).Success);
        return score;
    }

    [Fact]
    public void ABentNote_PlaysOnce_WithItsBendAsPitchWheelEvents_AndTheWheelBackAtTheCentre()
    {
        var score = BentSong(SecondBar, ThirdBeat);

        var events = EventsOf(BendPreview.Midi(score, BeatAt(score, SecondBar, ThirdBeat))!);

        var wheel = events.OfType<PitchBendEvent>().Select(bend => (int)bend.PitchValue).ToList();
        Assert.Single(events.OfType<NoteOnEvent>());
        Assert.Equal((byte)(int)BeatAt(score, SecondBar, ThirdBeat).Notes[0].RealValue, (byte)events.OfType<NoteOnEvent>().Single().NoteNumber);
        Assert.Contains(wheel, value => value > WheelCentre);
        Assert.Equal(WheelCentre, wheel[^1]);
        Assert.Contains(events, midiEvent => midiEvent is ProgramChangeEvent);
    }

    [Fact]
    public void ANoteWithNoBend_HasNothingToHear_AndAnotherNoteOfTheSongIsNotInIt()
    {
        var score = BentSong(0, 0);

        Assert.Null(BendPreview.Midi(score, BeatAt(score, 0, 1)));
        Assert.Single(EventsOf(BendPreview.Midi(score, BeatAt(score, 0, 0))!).OfType<NoteOnEvent>());
    }

    [Fact]
    public void ARollCurve_IsHeardWithItsExactWheel()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var note = BeatAt(score, 0, 0).Notes[0];
        NotePerformances.Set(note, new NotePerformance(PitchWheel: [new PitchWheelPoint(0, 0), new PitchWheelPoint(480, 2048), new PitchWheelPoint(960, 2048)]));

        var wheel = EventsOf(BendPreview.Midi(score, BeatAt(score, 0, 0))!).OfType<PitchBendEvent>().Select(bend => (int)bend.PitchValue).ToList();

        Assert.Contains(WheelCentre + 2048, wheel);
    }

    [Fact]
    public void TheTransport_GivesTheSoundOnlyWhenHearingIsOn_AndTheSongIsNotPlaying()
    {
        var score = BentSong(0, 0);
        using var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        using var transport = new EditorTransport(screen);
        var position = BeatPosition.Of(BeatAt(score, 0, 0));

        Assert.NotNull(transport.BendSound(position));
        transport.HearsEntries = false;
        Assert.Null(transport.BendSound(position));
        transport.HearsEntries = true;
        transport.Begin();
        Assert.Null(transport.BendSound(position));
    }

    [Fact]
    public void ASlowSong_IsHeardAtItsTempo()
    {
        var score = Bent(TestSongs.FromAlphaTex("\\title \"T\" \\tempo 60 . \\track \"G\" :4 5.6 6.6 7.6 8.6 |"), 0, GuitarBendKind.Bend);

        var tempo = EventsOf(BendPreview.Midi(score, BeatAt(score, 0, 0))!).OfType<SetTempoEvent>().Single();

        Assert.Equal(1_000_000L, tempo.MicrosecondsPerQuarterNote);
    }

    [Fact]
    public void ASongAt120_HasNoTempoInItsPreview()
    {
        var score = BentSong(0, 0);

        Assert.Empty(EventsOf(BendPreview.Midi(score, BeatAt(score, 0, 0))!).OfType<SetTempoEvent>());
    }

    [Theory]
    [InlineData("Release")]
    [InlineData("Hold")]
    public void ABendOnATiedNote_IsHeardFromTheFirstNoteOfItsTie(string kind)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 5.6 -.6 7.6 8.6 |");
        Bent(score, 0, GuitarBendKind.Bend);
        Bent(score, 1, GuitarBendKind.All.Single(candidate => candidate.Name == kind));

        var events = EventsOf(BendPreview.Midi(score, BeatAt(score, 0, 1))!);

        Assert.Single(events.OfType<NoteOnEvent>());
        Assert.Single(events.OfType<NoteOffEvent>());
        var wheel = WheelOf(events);
        Assert.Contains(wheel, value => value > WheelCentre);
        Assert.Equal(WheelCentre, wheel[^1]);
    }

    [Fact]
    public void ABendOnTheFirstNoteOfATie_EndsItsNoteWithTheBeat()
    {
        var score = Bent(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 5.6 -.6 7.6 8.6 |"), 0, GuitarBendKind.Bend);

        var preview = BendPreview.Midi(score, BeatAt(score, 0, 0))!;

        Assert.Single(EventsOf(preview).OfType<NoteOffEvent>());
        Assert.Equal(960, EndOfNote(preview));
    }

    private const string Eighths = "\\title \"T\" . \\track \"G\" :8 5.6 6.6 7.6 8.6 5.6 6.6 7.6 8.6 |";

    [Fact]
    public void ABentFirstEighthOfATripletFeel_IsHeardToItsSwungEnd()
    {
        var straight = Bent(TestSongs.FromAlphaTex(Eighths), 0, GuitarBendKind.Bend);
        var swung = TestSongs.FromAlphaTex(Eighths);
        swung.MasterBars[0].TripletFeel = TripletFeel.Triplet8th;
        Bent(swung, 0, GuitarBendKind.Bend);

        var preview = BendPreview.Midi(swung, BeatAt(swung, 0, 0))!;
        var events = EventsOf(preview);

        Assert.Equal(640, EndOfNote(preview));
        Assert.Equal(WheelOf(EventsOf(BendPreview.Midi(straight, BeatAt(straight, 0, 0))!)).Max(), WheelOf(events).Max());
    }

    [Fact]
    public void ABentSecondEighthOfAScottishPair_IsHeard()
    {
        var score = TestSongs.FromAlphaTex(Eighths);
        score.MasterBars[0].TripletFeel = TripletFeel.Scottish8th;
        Bent(score, 1, GuitarBendKind.Bend);

        var events = EventsOf(BendPreview.Midi(score, BeatAt(score, 0, 1))!);

        Assert.Single(events.OfType<NoteOnEvent>());
        Assert.Single(events.OfType<NoteOffEvent>());
    }

    [Theory]
    [InlineData(-120)]
    [InlineData(240)]
    public void ABentNoteWithATimingOffset_IsHeardWhole_WithoutItsNeighbourOfTheSamePitch(int offset)
    {
        var score = Bent(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 5.6 5.6 5.6 5.6 |"), 2, GuitarBendKind.Bend);
        var note = BeatAt(score, 0, 2).Notes[0];
        NotePerformances.Set(note, (NotePerformances.Get(note) ?? new NotePerformance()) with { OffsetTicks = offset });

        var events = EventsOf(BendPreview.Midi(score, BeatAt(score, 0, 2))!);

        Assert.Single(events.OfType<NoteOnEvent>());
        Assert.Single(events.OfType<NoteOffEvent>());
    }

    [Fact]
    public void ABentNoteSlightlyEarly_HasOneStartAndTheSameWheelAsOnTime()
    {
        const string Pairs = "\\title \"T\" . \\track \"G\" :4 5.6 5.6 5.6 5.6 |";
        var onTime = Bent(TestSongs.FromAlphaTex(Pairs), 2, GuitarBendKind.Bend);
        var early = Bent(TestSongs.FromAlphaTex(Pairs), 2, GuitarBendKind.Bend);
        var note = BeatAt(early, 0, 2).Notes[0];
        NotePerformances.Set(note, (NotePerformances.Get(note) ?? new NotePerformance()) with { OffsetTicks = -20 });

        var events = EventsOf(BendPreview.Midi(early, BeatAt(early, 0, 2))!);

        Assert.Single(events.OfType<NoteOnEvent>());
        Assert.Equal(WheelOf(EventsOf(BendPreview.Midi(onTime, BeatAt(onTime, 0, 2))!)), WheelOf(events));
    }

    [Fact]
    public void ABentNoteThatSoundsLongerThanItsBeat_HasItsEnd_AndTheWheelGoesBackAfterIt()
    {
        var score = BentSong(0, 0);
        var note = BeatAt(score, 0, 0).Notes[0];
        NotePerformances.Set(note, (NotePerformances.Get(note) ?? new NotePerformance()) with { LengthTicks = 1500 });

        var preview = BendPreview.Midi(score, BeatAt(score, 0, 0))!;

        Assert.Equal(1500, EndOfNote(preview));
        Assert.Equal(WheelCentre, WheelOf(EventsOf(preview))[^1]);
    }
}
