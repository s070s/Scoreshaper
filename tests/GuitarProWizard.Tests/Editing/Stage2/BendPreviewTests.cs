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
}
