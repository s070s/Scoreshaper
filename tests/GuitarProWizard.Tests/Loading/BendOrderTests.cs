using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A curve whose points are not in time order, as some Guitar Pro 7 and 8 files hold it.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class BendOrderTests
{
    private const int WheelAtRest = 8192;

    // A bend and release over the first note, with the places of its second, third and last point.
    private static byte[] SongWithBend(int second, int third, int last, string secondBeat = "r")
    {
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . :2 3.3{{b (0 2 2 0)}} {secondBeat} |");
        var note = FirstNote(score);
        List<BendPoint> points = [new(0, 0), new(second, 2), new(third, 2), new(last, 0)];
        note.BendPoints!.Clear();
        note.MaxBendPoint = null;
        points.ForEach(note.AddBendPoint);
        return TestSongs.ToGuitarProBytes(score);
    }

    private static Note FirstNote(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];

    // A file keeps the places as percent of the note, so they come back a hair off.
    private static (int, int)[] PointsOf(IEnumerable<BendPoint> points) =>
        [.. points.Select(point => ((int)Math.Round(point.Offset), (int)Math.Round(point.Value)))];

    [Theory]
    [InlineData(4, 57, 2, 4, 57, 60)]
    [InlineData(28, 33, 23, 28, 33, 60)]
    [InlineData(32, 32, 20, 32, 32, 60)]
    [InlineData(57, 32, 60, 57, 57, 60)]
    [InlineData(10, 20, 60, 10, 20, 60)]
    [InlineData(10, 20, 40, 10, 20, 40)]
    public void ABend_OpensWithItsPointsInTimeOrder_AndItsHeights(int second, int third, int last, int newSecond, int newThird, int newLast)
    {
        var score = ScoreReader.Load(SongWithBend(second, third, last));

        Assert.Equal([(0, 0), (newSecond, 2), (newThird, 2), (newLast, 0)], PointsOf(FirstNote(score).BendPoints!));
    }

    [Fact]
    public void AWhammyBarCurve_OpensWithItsPointsInTimeOrder()
    {
        var song = TestSongs.FromAlphaTex("\\title \"T\" . :2 3.3{tb (0 -4 -4 0)} r |");
        var beat = song.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        List<BendPoint> points = [new(0, 0), new(4, -4), new(57, -4), new(2, 0)];
        beat.WhammyBarPoints!.Clear();
        beat.MaxWhammyPoint = null;
        beat.MinWhammyPoint = null;
        points.ForEach(beat.AddWhammyBarPoint);

        var score = ScoreReader.Load(TestSongs.ToGuitarProBytes(song));

        var opened = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        Assert.Equal([(0, 0), (4, -4), (57, -4), (60, 0)], PointsOf(opened.WhammyBarPoints!));
    }

    [Fact]
    public void TheLastPointOfSuchABend_CanBeMoved()
    {
        var score = ScoreReader.Load(SongWithBend(4, 57, 2));
        var points = RollCurves.PointsOf(FirstNote(score));
        var item = new SelectedItem(NoteCommandTests.Beat(0, 0), null);

        var move = new RollCurvePointCommand(item, CurveEdit.Move, points.Count - 1, points[^1].Tick, BendCurve.WheelPerSemitone, RollCurveLimit.Guitar);

        Assert.True(move.Apply(score).Success);
    }

    [Fact]
    public void TheCurveOfSuchABend_CanBePastedOntoAnotherNote()
    {
        var score = ScoreReader.Load(SongWithBend(4, 57, 2, "5.3"));
        var note = FirstNote(score);
        var copied = new RollCopiedCurve(RollCurves.PointsOf(note), RollCurves.CurveTicks(note, NotePerformances.Get(note)));

        var paste = new RollCurvePasteCommand([new SelectedItem(NoteCommandTests.Beat(0, 1), null)], copied, RollCurveLimit.Guitar);

        Assert.True(paste.Apply(score).Success);
    }

    [Fact]
    public void SuchABend_ComesDownAgainInTheMidiFile()
    {
        var score = ScoreReader.Load(SongWithBend(4, 57, 2));

        var midi = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score)));
        var last = midi.GetTimedEvents().Last(timed => timed.Event is PitchBendEvent);

        Assert.Equal(WheelAtRest, (int)((PitchBendEvent)last.Event).PitchValue);
    }
}
