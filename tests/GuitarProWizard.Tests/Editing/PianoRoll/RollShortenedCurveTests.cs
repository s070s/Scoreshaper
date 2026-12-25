using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using Note = AlphaTab.Model.Note;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollWriteBackSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A bent note that is made shorter or cut keeps the part of its curve inside its new length (R3-D03-002).</summary>
public class RollShortenedCurveTests
{
    private const int WheelCentre = 8192;
    private const int Top = 4096;
    private const string HalfNote = ":2 3.5 r | r |";

    /// <summary>Up to the top in the middle of a half note and down again.</summary>
    private static readonly PitchWheelPoint[] UpAndDown = [new(0, 0), new(960, Top), new(1920, 0)];

    private static Note FirstNote(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];

    private static EditorScreen Curved(string bars = HalfNote)
    {
        var screen = Screen(bars);
        NotePerformances.Set(FirstNote(screen.Score), new NotePerformance(PitchWheel: UpAndDown));
        return screen;
    }

    private static List<string> Curves(Score score) =>
        [.. NoteBeats(score).SelectMany(beat => beat.Notes).Where(note => (int)note.RealValue == 48)
            .Select(note => string.Join(" ", (NotePerformances.Get(note)?.PitchWheel ?? []).Select(point => $"{point.Tick},{point.Value}")))];

    [Theory]
    [InlineData(960, "0,0 960,4096")]
    [InlineData(480, "0,0 480,2048")]
    public void SetLength_KeepsTheStartOfTheCurve(int length, string curve)
    {
        var screen = Curved();

        ApplyAndCheckUndo(screen, RollOperations.SetLength(screen.Score, ModelOf(screen), AllItems(screen), length).Command);

        Assert.Equal([curve], Curves(screen.Score));
    }

    [Fact]
    public void ResizingByTheMouse_CutsTheCurve()
    {
        var screen = Curved();
        var rig = new Rig(screen, 480, default);

        ApplyAndCheckUndo(screen, Assert.IsType<RollEdit>(rig.DragEnd(1920, 48, 960)).Command);

        Assert.Equal(["0,0 960,4096"], Curves(screen.Score));
    }

    [Fact]
    public void ANoteDrawnIntoABentNote_CutsItsCurve()
    {
        var screen = Curved();

        ApplyAndCheckUndo(screen, Command([NewNote(960, 480, 50)], 480, default));

        Assert.Equal(["0,0 960,4096"], Curves(screen.Score));
    }

    [Fact]
    public void CutAndChop_GiveEachPieceItsOwnPartOfTheCurve()
    {
        var cut = Curved();
        var chop = Curved();
        var rig = new Rig(cut, 480, default);
        rig.Gestures.Tool = RollTool.Cut;

        ApplyAndCheckUndo(cut, Assert.IsType<RollEdit>(rig.Click(960, 48)).Command);
        ApplyAndCheckUndo(chop, RollOperations.Chop(chop.Score, ModelOf(chop), AllItems(chop), 2).Command);

        Assert.Equal(["0,0 960,4096", "0,4096 960,0"], Curves(cut.Score));
        Assert.Equal(["0,0 960,4096", "0,4096 960,0"], Curves(chop.Score));
    }

    [Fact]
    public void SplitAtGrid_GivesEachPieceItsOwnPartOfTheCurve()
    {
        var screen = Curved();

        ApplyAndCheckUndo(screen, RollOperations.SplitAtGrid(screen.Score, ModelOf(screen), AllItems(screen), 480).Command);

        Assert.Equal(["0,0 480,2048", "0,2048 480,4096", "0,4096 480,2048", "0,2048 480,0"], Curves(screen.Score));
    }

    [Fact]
    public void AGuitarProBend_OfANoteMadeShorter_KeepsItsStart()
    {
        var screen = Screen(HalfNote);
        var note = FirstNote(screen.Score);
        note.BendType = BendType.Bend;
        note.BendPoints = new List<BendPoint> { new(0, 0), new(60, 4) };

        ApplyAndCheckUndo(screen, RollOperations.SetLength(screen.Score, ModelOf(screen), AllItems(screen), 960).Command);

        Assert.Equal("0,0 60,2", string.Join(" ", FirstNote(screen.Score).BendPoints!.Select(point => $"{(int)point.Offset},{(int)point.Value}")));
    }

    private static List<(long Time, int Value)> WheelOf(RollSaveRig rig)
    {
        Assert.Equal("", rig.Save("song.mid", out _));
        var midi = MidiFile.Read(new MemoryStream(File.ReadAllBytes(Path.Combine(rig.FolderPath, "song.mid"))));
        return [.. midi.GetTimedEvents().Where(timed => timed.Event is PitchBendEvent)
            .Select(timed => (timed.Time, (int)((PitchBendEvent)timed.Event).PitchValue))];
    }

    private static void AssertCentredFrom(RollSaveRig rig, long tick)
    {
        var wheel = WheelOf(rig);
        Assert.DoesNotContain(wheel, change => change.Time > tick && change.Value != WheelCentre);
        Assert.Equal(WheelCentre, wheel.Last(change => change.Time <= tick).Value);
    }

    [Fact]
    public void TheWheelIsCentred_WhenTheNoteAfterAShortenedOneStarts()
    {
        using var rig = new RollSaveRig(":2 3.5 5.5 |");
        NotePerformances.Set(FirstNote(rig.Score), new NotePerformance(PitchWheel: UpAndDown));

        rig.Apply(RollOperations.SetLength(rig.Score, rig.Model(), [rig.Model().NotesInBar(0)[0].Item], 960).Command!);

        AssertCentredFrom(rig, 960);
    }

    [Fact]
    public void AMidiSave_SendsNoWheelPointAfterTheEndOfItsNote()
    {
        using var rig = new RollSaveRig(":4 3.5 5.5 r r |");
        NotePerformances.Set(FirstNote(rig.Score), new NotePerformance(PitchWheel: UpAndDown));

        AssertCentredFrom(rig, 960);
    }
}
