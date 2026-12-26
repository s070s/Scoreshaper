using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;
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

    // ----- A mark that decides the length takes the exact length away (SS-QB7-C01-B02) -----

    private const string Riff = "\\title \"T\" . :4 3.6 5.6 7.6 8.6 | -.6 5.6 7.6 8.6 |";
    private const int ExactLength = 400;

    private static IEditCommand MarkCommand(string kind, IReadOnlyList<SelectedItem> items, bool isOn = true) => kind switch
    {
        "score palm mute" => new PalmMuteCommand(items, isOn),
        "score let ring" => new LetRingCommand(items, isOn),
        "score dead note" => new DeadNoteCommand(items, isOn),
        "score staccato" => new ArticulationCommand(items, NoteFlag.Staccato, isOn),
        "roll palm mute" => new RollTechniqueCommand(items, RollTechnique.PalmMute, isOn),
        "roll let ring" => new RollTechniqueCommand(items, RollTechnique.LetRing, isOn),
        "roll dead note" => new RollTechniqueCommand(items, RollTechnique.DeadNote, isOn),
        _ => new RollMarkCommand(items, RollMark.Staccato, isOn),
    };

    private static void AssertValues(Note note, int? length)
    {
        var values = NotePerformances.Get(note)!;
        Assert.Equal(length, values.LengthTicks);
        Assert.Equal(90, values.Velocity);
        Assert.Equal(10, values.OffsetTicks);
    }

    private static void GiveExactLength(Note note) => NotePerformances.Set(note, new NotePerformance(Velocity: 90, OffsetTicks: 10, LengthTicks: ExactLength));

    [Theory]
    [InlineData("score palm mute")]
    [InlineData("score let ring")]
    [InlineData("score dead note")]
    [InlineData("score staccato")]
    [InlineData("roll palm mute")]
    [InlineData("roll let ring")]
    [InlineData("roll dead note")]
    [InlineData("roll staccato")]
    public void TurningTheMarkOn_TakesTheExactLengthAway_AndUndoGivesItBack(string kind)
    {
        var score = TestSongs.FromAlphaTex(Riff);
        GiveExactLength(NoteAt(score, 0, 1));
        var command = MarkCommand(kind, [new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), null)]);

        Assert.True(command.Apply(score).Success);
        AssertValues(NoteAt(score, 0, 1), null);

        command.Undo(score);
        AssertValues(NoteAt(score, 0, 1), ExactLength);
    }

    [Theory]
    [InlineData("score palm mute")]
    [InlineData("score let ring")]
    [InlineData("score dead note")]
    [InlineData("score staccato")]
    [InlineData("roll palm mute")]
    [InlineData("roll let ring")]
    [InlineData("roll dead note")]
    [InlineData("roll staccato")]
    public void TurningTheMarkOnALaterPieceOfATie_ClearsTheFirstNoteInItsOwnBar(string kind)
    {
        var score = TestSongs.FromAlphaTex(Riff);
        Assert.True(NoteAt(score, 1, 0).IsTieDestination);
        GiveExactLength(NoteAt(score, 0, 3));
        var command = MarkCommand(kind, [new SelectedItem(new BeatPosition(0, 0, 1, 0, 0), null)]);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        AssertValues(NoteAt(score, 0, 3), null);
        command.Undo(score);
        AssertValues(NoteAt(score, 0, 3), ExactLength);
    }

    [Theory]
    [InlineData("score palm mute")]
    [InlineData("score staccato")]
    [InlineData("roll palm mute")]
    [InlineData("roll staccato")]
    public void TakingAMarkOff_AndANoteWithoutValues_ChangeNoLength(string kind)
    {
        var score = TestSongs.FromAlphaTex(Riff);
        var plain = NoteAt(score, 0, 2);
        Assert.True(MarkCommand(kind, [new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), null), new SelectedItem(new BeatPosition(0, 0, 0, 0, 2), null)]).Apply(score).Success);
        Assert.Null(NotePerformances.Get(plain));
        GiveExactLength(NoteAt(score, 0, 1));

        Assert.True(MarkCommand(kind, [new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), null)], isOn: false).Apply(score).Success);

        AssertValues(NoteAt(score, 0, 1), ExactLength);
    }

    private static long FirstMidiLength(Score score) =>
        MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().OrderBy(note => note.Time).First().Length;

    [Theory]
    [InlineData("score palm mute")]
    [InlineData("roll palm mute")]
    public void APalmMutedNoteWithAnExactLength_EndsAfter80Milliseconds_InTheMidiFile(string kind)
    {
        var score = TestSongs.FromAlphaTex(Riff);
        NotePerformances.Set(NoteAt(score, 0, 0), new NotePerformance(LengthTicks: ExactLength));
        var typed = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6{pm} 5.6 7.6 8.6 |");

        Assert.True(MarkCommand(kind, [new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)]).Apply(score).Success);

        // alphaTab's palm mute is 80 ms (about 160 ticks here), as for a note that never had an exact length.
        Assert.Equal(FirstMidiLength(typed), FirstMidiLength(score));
        Assert.InRange(FirstMidiLength(score), 140, 180);
    }

    [Theory]
    [InlineData("")]
    [InlineData("D")]
    public void AStrumWithLetRing_TakesTheExactLengthAway_AndUndoGivesItBack(string rhythm)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . (0.6 2.5).2 3.6.2 |");
        var chord = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        chord.Notes.ToList().ForEach(GiveExactLength);
        var command = new StrumCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null)], new StrumSettings(StrumDirection.Keep, StrumSettings.MediumTicks, LetRingChoice.On, rhythm));

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.All(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes, note => Assert.Null(NotePerformances.Get(note)?.LengthTicks));
        command.Undo(score);
        Assert.All(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes, note => AssertValues(note, ExactLength));
    }
}
