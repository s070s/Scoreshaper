using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A beat the roll writes anew takes over what goes on through its time: the loudness (R3-D03-007), a hairpin and an octave line (R4-E14-004).</summary>
public class RollRunningMarksTests
{
    private const int Bar = 4 * Quarter;
    private const int FiveSixteenths = 1200;
    private const int Pitch = 50;
    private const string WithEmptyBars = ":4 3.5 5.5 7.5 8.5 | r.1 | r.1 | 3.5 5.5 7.5 8.5";

    private static Score Marked(string bars)
    {
        var score = Screen(bars).Score;
        foreach (var beat in Beats(score))
        {
            SetLoudness(beat, DynamicValue.MF);
        }

        return score;
    }

    private static void SetLoudness(Beat beat, DynamicValue dynamics)
    {
        beat.Dynamics = dynamics;
        foreach (var note in beat.Notes)
        {
            note.Dynamics = dynamics;
        }
    }

    private static IEnumerable<Beat> Beats(Score score) => score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats);

    private static RollModel ModelOf(Score score) => RollModel.Build(score, 0, 0);

    private static RollNote NoteAt(Score score, long start) =>
        Enumerable.Range(0, score.MasterBars.Count).SelectMany(ModelOf(score).NotesInBar).Single(note => note.Start == start);

    private static RollChangeCommand Change(IReadOnlyList<SelectedItem> removals, params RollNoteChange[] additions) => new(0, 0, 0, removals, additions, "Test change");

    /// <summary>The note that starts at <paramref name="from"/>, moved to <paramref name="start"/> with a new length.</summary>
    private static RollChangeCommand Move(Score score, long from, long start, int ticks)
    {
        var note = NoteAt(score, from);
        return Change([note.Item], new RollNoteChange(start, ticks, ticks, note.Pitch, note.Item));
    }

    private static RollChangeCommand Paste(Score score, long from, long to) =>
        RollOperations.PasteAt(ModelOf(score), RollOperations.Copy(score, ModelOf(score), [NoteAt(score, from).Item]), to, stepTicks: 240).Command!;

    private static void Apply(Score score, RollChangeCommand command)
    {
        EditTestHelper.AssertUndoRestoresBytes(score, command);
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
    }

    [Theory]
    [InlineData("drawn", Bar + Quarter)]
    [InlineData("drawn", Bar + (3 * Quarter))]
    [InlineData("moved", Bar + Quarter)]
    [InlineData("pasted", Bar + 480)]
    public void ANewNoteThatNeedsATie_LeavesTheOneLoudnessMarkOfTheSong(string way, long start)
    {
        var score = Marked(WithEmptyBars);

        Apply(score, way switch
        {
            "drawn" => Change([], NewNote(start, FiveSixteenths, Pitch)),
            "moved" => Move(score, 0, start, FiveSixteenths),
            _ => Paste(score, 0, start),
        });

        Assert.All(Beats(score), beat => Assert.Equal(DynamicValue.MF, beat.Dynamics));
        Assert.All(Beats(score).SelectMany(beat => beat.Notes), note => Assert.Equal(DynamicValue.MF, note.Dynamics));
    }

    [Fact]
    public void ATiedPieceWhereANoteHasGone_TakesTheLoudnessOfItsOwnNote()
    {
        var score = Marked(":4 3.5 5.5 7.5 8.5");
        foreach (var beat in Beats(score).Skip(1))
        {
            SetLoudness(beat, DynamicValue.P);
        }

        var first = NoteAt(score, 0);
        Apply(score, Change([first.Item, NoteAt(score, Quarter).Item], new RollNoteChange(0, 1440, 1440, first.Pitch, first.Item)));

        Assert.Equal(
            [DynamicValue.MF, DynamicValue.MF, DynamicValue.P, DynamicValue.P],
            Beats(score).Where(beat => beat.Notes.Count > 0).Select(beat => beat.Dynamics));
    }

    // ----- Hairpins and octave lines -----

    private static Score Lined(string line)
    {
        var score = Screen(":4 3.5 5.5 7.5 8.5 | r.1").Score;
        List<SelectedItem> items = [.. Enumerable.Range(0, 4).Select(beat => new SelectedItem(new BeatPosition(0, 0, 0, 0, beat), null))];
        IEditCommand command = line == "8va" ? new OctaveLineCommand(items, Ottavia._8va) : new HairpinCommand(items, CrescendoType.Crescendo);
        Assert.True(command.Apply(score).Success);
        return score;
    }

    private static bool HasLine(Beat beat, string line) => line == "8va" ? beat.Ottava == Ottavia._8va : beat.Crescendo == CrescendoType.Crescendo;

    [Theory]
    [InlineData("hairpin", "drawn")]
    [InlineData("hairpin", "moved")]
    [InlineData("hairpin", "last moved")]
    [InlineData("hairpin", "split")]
    [InlineData("hairpin", "pasted")]
    [InlineData("8va", "drawn")]
    [InlineData("8va", "moved")]
    [InlineData("8va", "last moved")]
    [InlineData("8va", "split")]
    [InlineData("8va", "pasted")]
    public void ANewBeatInsideALine_LeavesTheLineUnbroken(string line, string way)
    {
        var score = Lined(line);
        var second = NoteAt(score, Quarter);

        Apply(score, way switch
        {
            "drawn" => Change([], NewNote(1440, 480, Pitch)),
            "moved" => Move(score, Quarter, 1440, Quarter),
            "last moved" => Move(score, 3 * Quarter, 3360, 480),
            "split" => Change(
                [second.Item],
                new RollNoteChange(Quarter, 480, 480, second.Pitch, second.Item, Piece: NotePiece.First),
                new RollNoteChange(1440, 480, 480, second.Pitch, second.Item, Piece: NotePiece.Last)),
            _ => Paste(score, 0, 1440),
        });

        Assert.All(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats, beat => Assert.True(HasLine(beat, line), $"beat {beat.Index + 1}"));
        Assert.All(score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats, beat => Assert.False(HasLine(beat, line)));
    }

    [Theory]
    [InlineData("hairpin")]
    [InlineData("8va")]
    public void ANoteDrawnAfterTheEndOfALine_DoesNotGetIt(string line)
    {
        var score = Lined(line);

        Apply(score, Change([], NewNote(Bar + Quarter, 480, Pitch)));

        Assert.All(score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats, beat => Assert.False(HasLine(beat, line)));
    }
}
