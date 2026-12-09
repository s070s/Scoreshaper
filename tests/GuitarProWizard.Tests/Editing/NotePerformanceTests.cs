using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class NotePerformanceTests
{
    private static readonly NotePerformance Values = new(
        Velocity: 90,
        OffsetTicks: -30,
        LengthTicks: 2000,
        PitchWheel: [new PitchWheelPoint(0, 0), new PitchWheelPoint(480, 4096)],
        Keyswitch: 24);

    private static Note NoteAt(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes[0];

    private static void AssertSame(NotePerformance? expected, NotePerformance? actual)
    {
        Assert.NotNull(actual);
        Assert.Equal(expected!.Velocity, actual.Velocity);
        Assert.Equal(expected.OffsetTicks, actual.OffsetTicks);
        Assert.Equal(expected.LengthTicks, actual.LengthTicks);
        Assert.Equal(expected.Keyswitch, actual.Keyswitch);
        Assert.Equal(expected.Wheel, actual.Wheel);
    }

    [Fact]
    public void Set_StoresEveryValue_AndNullOrEmptyTakesThemAway()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var note = NoteAt(score, 0, 0);
        Assert.Null(NotePerformances.Get(note));

        NotePerformances.Set(note, Values);
        AssertSame(Values, NotePerformances.Get(note));
        Assert.Null(NotePerformances.Get(NoteAt(score, 0, 1)));

        NotePerformances.Set(note, new NotePerformance());
        Assert.False(NotePerformances.Has(note));

        NotePerformances.Set(note, Values);
        NotePerformances.Set(note, null);
        Assert.Null(NotePerformances.Get(note));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(128)]
    public void Set_RefusesAVelocityOutsideOneTo127(int velocity)
    {
        var note = NoteAt(TestSongs.FromAlphaTex(TwoBars), 0, 0);

        Assert.Throws<ArgumentOutOfRangeException>(() => NotePerformances.Set(note, new NotePerformance(Velocity: velocity)));
        Assert.Null(NotePerformances.Get(note));
    }

    [Fact]
    public void Problem_NamesOutOfRangeLengthKeyswitchAndWheel()
    {
        Assert.Equal("", Values.Problem());
        Assert.NotEqual("", new NotePerformance(LengthTicks: 0).Problem());
        Assert.NotEqual("", new NotePerformance(Keyswitch: 128).Problem());
        Assert.NotEqual("", new NotePerformance(PitchWheel: [new PitchWheelPoint(0, 8192)]).Problem());
        Assert.NotEqual("", new NotePerformance(PitchWheel: [new PitchWheelPoint(480, 0), new PitchWheelPoint(0, 0)]).Problem());
    }

    [Fact]
    public void Undo_RestoresTheOldValues_AndRedoSetsTheNewOnes()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var original = new NotePerformance(Velocity: 40);
        NotePerformances.Set(NoteAt(score, 0, 0), original);
        var command = new TestEditCommand(0, 0, 0, beat => NotePerformances.Set(beat.Notes[0], Values), "Set values");

        Assert.True(command.Apply(score).Success);
        AssertSame(Values, NotePerformances.Get(NoteAt(score, 0, 0)));

        command.Undo(score);
        AssertSame(original, NotePerformances.Get(NoteAt(score, 0, 0)));

        Assert.True(command.Apply(score).Success);
        AssertSame(Values, NotePerformances.Get(NoteAt(score, 0, 0)));
    }

    [Fact]
    public void Undo_OfANoteWithoutValues_LeavesItWithoutValues()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var command = new TestEditCommand(0, 0, 1, beat => NotePerformances.Set(beat.Notes[0], Values), "Set values");

        command.Apply(score);
        command.Undo(score);

        Assert.All(score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes), note => Assert.Null(NotePerformances.Get(note)));
    }

    [Fact]
    public void CopyAndPaste_CarryTheValuesWithTheNote_AndUndoTakesThemAway()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        NotePerformances.Set(NoteAt(score, 0, 1), Values);
        var copied = ClipboardContent.Copy(score, [new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), null)], out string problem);
        Assert.Equal("", problem);

        // Changing the original later must not change what the clipboard holds.
        NotePerformances.Set(NoteAt(score, 0, 1), new NotePerformance(Velocity: 10));
        var paste = new PasteCommand(copied!, new BeatPosition(0, 0, 1, 0, 2));

        Assert.True(paste.Apply(score).Success);
        AssertSame(Values, NotePerformances.Get(NoteAt(score, 1, 2)));
        Assert.Null(NotePerformances.Get(NoteAt(score, 1, 1)));

        paste.Undo(score);
        Assert.Null(NotePerformances.Get(NoteAt(score, 1, 2)));
        Assert.Equal(10, NotePerformances.Get(NoteAt(score, 0, 1))!.Velocity);
    }

    [Fact]
    public void Move_ToOtherStringAndFret_KeepsTheValues()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        NotePerformances.Set(NoteAt(score, 0, 0), Values);

        Assert.True(MoveNoteCommand.ToOtherString(Beat(0, 0), LowestString, SecondLowestString, 5).Apply(score).Success);

        var moved = NoteAt(score, 0, 0);
        Assert.Equal(SecondLowestString, (int)moved.String);
        AssertSame(Values, NotePerformances.Get(moved));
    }

    [Fact]
    public void DeleteAndUndo_BringTheValuesBackWithTheNote()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        NotePerformances.Set(NoteAt(score, 0, 2), Values);
        var delete = new DeleteSelectionCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 2), null)]);

        Assert.True(delete.Apply(score).Success);
        Assert.Empty(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2].Notes);

        delete.Undo(score);
        AssertSame(Values, NotePerformances.Get(NoteAt(score, 0, 2)));
    }
}
