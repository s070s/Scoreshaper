using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollWriteBackSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// A note that sounds a little early or late keeps a plain written value when it is resized, cut, joined or made legato: the sound ends where it
/// was asked to and the written note on its own line (R4-E15-004).
/// </summary>
public class RollWrittenEndTests
{
    private const int Pitch = 48; // "3.5"
    private const int Eighth = 480;
    private const string OneQuarter = ":4 r 3.5 r r | r |";

    /// <summary>A song with the exact values given to the first note of the beats named: (beat of bar 1, offset, sound length or null).</summary>
    private static EditorScreen Song(string bars, params (int Beat, int Offset, int? Length)[] values)
    {
        var screen = Screen(bars);
        var beats = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        foreach (var (beat, offset, length) in values)
        {
            NotePerformances.Set(beats[beat].Notes[0], new NotePerformance(OffsetTicks: offset, LengthTicks: length));
        }

        return screen;
    }

    private static Rig RigOf(EditorScreen screen, RollTool tool = RollTool.Pencil)
    {
        var rig = new Rig(screen, Eighth, default);
        rig.Gestures.Tool = tool;
        return rig;
    }

    private static void Apply(EditorScreen screen, RollAction? action) => ApplyAndCheckUndo(screen, Assert.IsType<RollEdit>(action).Command);

    [Theory]
    [InlineData(40)]
    [InlineData(-40)]
    public void ResizingTheEndToABeat_WritesAPlainHalf(int offset)
    {
        var screen = Song(OneQuarter, (1, offset, null));

        Apply(screen, RigOf(screen).DragEnd(1920 + offset, Pitch, 2880));

        Assert.Equal("0+960:Quarter:r 960+1920:Half:48 2880+960:Quarter:r", Describe(screen.Score));
        Assert.Equal([$"{960 + offset}+{1920 - offset}"], NotesRead(screen.Score));
    }

    [Theory]
    [InlineData(40)]
    [InlineData(-40)]
    public void ShorteningANoteBeforeAnother_WritesAPlainEighth(int offset)
    {
        var screen = Song(":4 r 3.5 5.5 r | r |", (1, offset, null));

        Apply(screen, RigOf(screen).DragEnd(1920 + offset, Pitch, 1440));

        Assert.Equal("0+960:Quarter:r 960+480:Eighth:48 1440+480:Eighth:r 1920+960:Quarter:50 2880+960:Quarter:r", Describe(screen.Score));
        Assert.Equal([$"{960 + offset}+{480 - offset}", "1920+960"], NotesRead(screen.Score));
    }

    [Theory]
    [InlineData(40)]
    [InlineData(-40)]
    public void DraggingTheStartToALine_KeepsTheWrittenEndAndTheEndOfTheSound(int offset)
    {
        var screen = Song(OneQuarter, (1, offset, null));
        var rig = RigOf(screen);

        Apply(screen, rig.Drag(rig.View.XOf(960 + offset) + 2, rig.Y(Pitch), rig.X(Eighth), rig.Y(Pitch)));

        Assert.Equal("0+480:Eighth:r 480+1440:Quarter.:48 1920+1920:Half:r", Describe(screen.Score));
        Assert.Equal([$"480+{1440 + offset}"], NotesRead(screen.Score));
    }

    private const string TwoEighths = "0+960:Quarter:r 960+480:Eighth:48 1440+480:Eighth:48 1920+1920:Half:r";

    private static List<string> TwoHalves(int offset) => [$"{960 + offset}+{480 - offset}", $"1440+{480 + offset}"];

    [Theory]
    [InlineData(40)]
    [InlineData(-40)]
    public void CuttingInTheMiddle_GivesTwoPlainEighths(int offset)
    {
        var screen = Song(OneQuarter, (1, offset, null));

        Apply(screen, RigOf(screen, RollTool.Cut).Click(1440, Pitch));

        Assert.Equal(TwoEighths, Describe(screen.Score));
        Assert.Equal(TwoHalves(offset), NotesRead(screen.Score));
    }

    [Theory]
    [InlineData(40)]
    [InlineData(-40)]
    public void SplitAtGridAndChop_GiveTwoPlainEighths(int offset)
    {
        var split = Song(OneQuarter, (1, offset, null));
        var chop = Song(OneQuarter, (1, offset, null));

        ApplyAndCheckUndo(split, RollOperations.SplitAtGrid(split.Score, ModelOf(split), AllItems(split), Eighth).Command);
        ApplyAndCheckUndo(chop, RollOperations.Chop(chop.Score, ModelOf(chop), AllItems(chop), 2).Command);

        Assert.All(new[] { split, chop }, screen => Assert.Equal(TwoEighths, Describe(screen.Score)));
        Assert.All(new[] { split, chop }, screen => Assert.Equal(TwoHalves(offset), NotesRead(screen.Score)));
    }

    [Fact]
    public void CuttingAQuarterThatSoundsShort_WritesTwoEighthsAndKeepsItsEnd()
    {
        var screen = Song(OneQuarter, (1, 0, 900));

        Apply(screen, RigOf(screen, RollTool.Cut).Click(1440, Pitch));

        Assert.Equal(TwoEighths, Describe(screen.Score));
        Assert.Equal(["960+480", "1440+420"], NotesRead(screen.Score));
    }

    [Theory]
    [InlineData(40, 40)]
    [InlineData(-40, -40)]
    [InlineData(40, -40)]
    public void Join_WritesAPlainHalf(int first, int second)
    {
        var screen = Song(":4 r 3.5 3.5 r | r |", (1, first, null), (2, second, null));

        ApplyAndCheckUndo(screen, RollOperations.Join(screen.Score, ModelOf(screen), AllItems(screen)).Command);

        Assert.Equal("0+960:Quarter:r 960+1920:Half:48 2880+960:Quarter:r", Describe(screen.Score));
        Assert.Equal([$"{960 + first}+{1920 + second - first}"], NotesRead(screen.Score));
    }

    [Theory]
    [InlineData(40, 40)]
    [InlineData(-40, -40)]
    [InlineData(40, -40)]
    [InlineData(-40, 40)]
    public void Legato_WritesToTheWrittenStartOfTheNextNote(int first, int second)
    {
        var screen = Song(":4 r :8 3.5 r :4 5.5 r | r |", (1, first, null), (3, second, null));

        ApplyAndCheckUndo(screen, RollOperations.Legato(screen.Score, ModelOf(screen), [ItemOf(screen, Pitch)]).Command);

        Assert.Equal("0+960:Quarter:r 960+960:Quarter:48 1920+960:Quarter:50 2880+960:Quarter:r", Describe(screen.Score));
        // The note sounds until the next one is heard, also when that one sounds beside its written place.
        Assert.Equal($"{960 + first}+{960 + second - first}", NotesRead(screen.Score)[0]);
    }

    [Fact]
    public void Legato_TakesTheBarOfTheLastWrittenNote()
    {
        var screen = Screen(":4 r 3.5 3.5 3.5 | 5.5 r r r |");
        var late = screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0];
        NotePerformances.Set(late, new NotePerformance(OffsetTicks: -10));

        ApplyAndCheckUndo(screen, RollOperations.Legato(screen.Score, ModelOf(screen), AllItems(screen)).Command);

        Assert.Equal("0+3840:Whole:50", Describe(screen.Score, 1));
    }

    [Fact]
    public void ShortenOverlaps_EndsTheSoundAndNeverWritesALongerNote()
    {
        var screen = Song(":4 3.5 r 3.5 r | r |", (0, 0, 3840));

        ApplyAndCheckUndo(screen, RollOperations.ShortenOverlaps(screen.Score, ModelOf(screen), AllItems(screen)).Command);

        Assert.Equal("0+960:Quarter:48 960+960:Quarter:r 1920+960:Quarter:48 2880+960:Quarter:r", Describe(screen.Score));
        Assert.Equal(["0+1920", "1920+960"], NotesRead(screen.Score));
    }

    [Fact]
    public void TwoNotesOfOnePitchWrittenTogether_DoNotShortenEachOther()
    {
        var screen = Screen(":4 (3.5 8.6) r r r | r |");
        var notes = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes;
        NotePerformances.Set(notes[1], new NotePerformance(OffsetTicks: 12));

        var result = RollOperations.ShortenOverlaps(screen.Score, ModelOf(screen), AllItems(screen));

        Assert.True(result.IsRefused, "the notes were shortened");
    }

    [Theory]
    [InlineData(-10, 1100)]
    [InlineData(10, 1750)]
    public void ACutBesideTheWrittenNote_DoesNothing(int offset, int click)
    {
        var screen = Song(OneQuarter, (1, offset, null));

        var message = Assert.IsType<RollMessage>(RigOf(screen, RollTool.Cut).Click(click, Pitch));

        Assert.Equal(RollGestures.CutOnTheEdgeSentence, message.Text);
    }

    [Fact]
    public void AnAltCutJustBehindTheWrittenStart_DoesNothing()
    {
        var screen = Song(OneQuarter, (1, -10, null));
        var rig = RigOf(screen, RollTool.Cut);

        rig.Gestures.Press(rig.X(960), rig.Y(Pitch), RollButton.Left, RollModifiers.Alt, 1);
        rig.Gestures.Release(rig.X(960), rig.Y(Pitch));

        Assert.Equal(RollGestures.CutOnTheEdgeFreeSentence, Assert.IsType<RollMessage>(rig.Gestures.Finished).Text);
    }

    [Theory]
    [InlineData(40)]
    [InlineData(-40)]
    public void ABeatKey_TakesTheBeatOfTheBarTheNoteIsWrittenIn(int offset)
    {
        var screen = Screen(":4 r r r r | \\ts 3 8 :8 3.5 r r |");
        var note = screen.Score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0];
        NotePerformances.Set(note, new NotePerformance(OffsetTicks: offset));

        ApplyAndCheckUndo(screen, RollKeyEdits.MoveInTime(ModelOf(screen), AllItems(screen), Keys, 1, true).Command);

        Assert.Equal([$"{3840 + Eighth + offset}+{Eighth}"], NotesRead(screen.Score));
    }
}
