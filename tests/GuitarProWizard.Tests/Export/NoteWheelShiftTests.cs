using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Export;

/// <summary>A bend, slide or whammy move goes with the note when its playing start is moved, and never reaches into the next note.</summary>
[Collection(AlphaTabCollection.Name)]
public class NoteWheelShiftTests
{
    private const int Centre = 8192;

    private static Score Song(string bars) => TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"G\" {bars}");

    private static Beat BeatOf(Score score, int beat, int voice = 0) => score.Tracks[0].Staves[0].Bars[0].Voices[voice].Beats[beat];

    /// <summary>Moves the start of each note of the beat by its own number of ticks, in the order of the notes.</summary>
    private static Score Moved(string bars, int beat, params int[] offsets)
    {
        var score = Song(bars);
        var notes = BeatOf(score, beat).Notes;
        for (int index = 0; index < offsets.Length; index++)
        {
            NotePerformances.Set(notes[index], new NotePerformance(OffsetTicks: offsets[index]));
        }

        return score;
    }

    private static List<(long Time, int Value)> Wheel(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetTimedEvents().Where(timed => timed.Event is PitchBendEvent)
            .Select(timed => (timed.Time, (int)((PitchBendEvent)timed.Event).PitchValue))];

    /// <summary>The wheel positions away from the centre, in time order.</summary>
    private static List<(long Time, int Value)> Bent(Score score) => [.. Wheel(score).Where(point => point.Value != Centre).Order()];

    private static List<(long Time, int Value)> Later(IEnumerable<(long Time, int Value)> points, long ticks) =>
        [.. points.Select(point => (point.Time + ticks, point.Value))];

    [Fact]
    public void APreBend_OfANoteThatStartsEarlier_IsSetWhereTheNoteStarts()
    {
        const string bars = ":8 5.3 5.3{b (4 4)} r r r r r r |";

        var bent = Bent(Moved(bars, 1, -20));

        Assert.Equal(460, bent[0].Time);
        Assert.Equal(Bent(Song(bars))[0].Value, bent[0].Value);
    }

    [Fact]
    public void ABend_OfASwungNote_IsLaterByTheSameDelay()
    {
        const string bars = ":8 5.3 5.3{b (0 4)} r r r r r r |";

        Assert.Equal(Later(Bent(Song(bars)), 80), Bent(Moved(bars, 1, 80)));
    }

    [Fact]
    public void TwoBentNotesOfAChord_WithOneDelay_MoveOnce()
    {
        const string bars = ":4 5.6 (5.3{b (0 4)} 5.2{b (0 4)}) r r |";

        Assert.Equal(Later(Bent(Song(bars)), 100), Bent(Moved(bars, 1, 100, 100)));
    }

    [Fact]
    public void ADiveOfAStrummedChord_StartsWithTheFirstString()
    {
        const string bars = ":4 r (0.1 0.2 0.3 0.4 0.5 0.6){tb (0 -8)} r r |";

        Assert.Equal(Later(Bent(Song(bars)), 10), Bent(Moved(bars, 1, 10, 20, 30, 40, 50, 60)));
    }

    [Fact]
    public void AnOwnCurve_OfANoteThatStartsEarlier_IsNotPutBackAtTheWrittenTime()
    {
        var score = Song(":4 5.3 5.3 r r |");
        NotePerformances.Set(BeatOf(score, 1).Notes[0], new NotePerformance(OffsetTicks: -40, PitchWheel: [new PitchWheelPoint(0, 4096), new PitchWheelPoint(480, 0)]));

        var wheel = Wheel(score);

        Assert.Contains((920, Centre + 4096), wheel);
        Assert.DoesNotContain((960, Centre), wheel);
    }

    [Fact]
    public void AShiftedLongBassNote_LeavesTheSlideOfTheMelodyWhereItIs()
    {
        const string bars = "\\voice :2 3.6 r | \\voice :4 5.2{ss} 7.2 r r |";

        Assert.Equal(Bent(Song(bars)), Bent(Moved(bars, 0, 30)));
    }

    [Fact]
    public void ASwungShiftSlide_IsAtTheCentreFromTheStartOfTheNextNote()
    {
        var score = Moved(":8 5.6 5.3{ss} 7.3 r r r r r |", 1, 80);

        var wheel = Wheel(score);

        Assert.DoesNotContain(wheel, point => point.Time >= 960 && point.Value != Centre);
    }

    [Fact]
    public void ASwungVibrato_DoesNotShakeTheNextNote()
    {
        var score = Moved(":8 5.6 5.3{v} 7.3 r r r r r |", 1, 80);

        var wheel = Wheel(score);

        Assert.Contains(wheel, point => point.Time >= 560 && point.Value != Centre);
        Assert.DoesNotContain(wheel, point => point.Time < 560 && point.Value != Centre);
        Assert.DoesNotContain(wheel, point => point.Time >= 960 && point.Value != Centre);
    }
}
