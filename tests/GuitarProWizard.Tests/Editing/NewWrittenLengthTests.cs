using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Tests.Playback;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A new written length takes the old exact sound length away, on the first note of the tie, and one Undo brings it back.</summary>
public class NewWrittenLengthTests
{
    private static Score Tex(string bars) => TestSongs.FromAlphaTex("\\title \"T\" . " + bars);

    private static List<SelectedItem> Items(params BeatPosition[] positions) => [.. positions.Select(position => new SelectedItem(position, null))];

    private static List<int?> Exact(Score score) => [.. ScoreFacts.AllNotes(score).Select(note => NotePerformances.Get(note)?.LengthTicks)];

    private static (long Start, long End)[] Sounds(Score score) =>
        [.. SoundProbe.NotesOfFile(MidiWriter.ToBytes(score)).Select(note => (note.StartTicks, note.StartTicks + note.LengthTicks))];

    /// <summary>The song with this exact length on the notes of the given numbers.</summary>
    private static Score WithExact(string song, int length, params int[] noteNumbers)
    {
        var score = Tex(song);
        foreach (int number in noteNumbers)
        {
            NotePerformances.Set(ScoreFacts.AllNotes(score).ElementAt(number), new NotePerformance(LengthTicks: length));
        }

        return score;
    }

    private static void ApplyThenUndo(Score score, IEditCommand command, Action check)
    {
        var before = Exact(score);
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        check();
        command.Undo(score);
        Assert.Equal(before, Exact(score));
    }

    private static IEditCommand Command(string name) => name switch
    {
        "shorter" => new SetLengthCommand([Beat(0, 0)], Duration.Sixteenth),
        "push" => new SetLengthCommand([Beat(0, 0)], Duration.Half),
        "half" => new HalfDoubleCommand(Items(Beat(0, 0)), false),
        "double" => new HalfDoubleCommand(Items(Beat(0, 0)), true),
        "lengthen" => new LengthenIntoGapsCommand(Items(Beat(0, 0))),
        "split" => new SplitCommand([Beat(0, 0)]),
        _ => new ArpeggioCommand(Items(Beat(0, 0)), ArpeggioPattern.Up, ArpeggioSubdivision.Eighth, [], 1),
    };

    [Theory]
    [InlineData("shorter", ":4 5.6 r r r |", 240)]
    [InlineData("push", ":4 5.6 7.6 8.6 9.6 |", 1920)]
    [InlineData("half", ":4 5.6 r r r |", 480)]
    [InlineData("double", ":4 5.6 r r r |", 1920)]
    [InlineData("lengthen", ":4 5.6 r 7.6 r |", 1920)]
    [InlineData("split", ":4 5.6 r r r |", 480)]
    [InlineData("arpeggio", ":4 (5.6 7.5) r r r |", 480)]
    public void LengthCommand_TheNoteSoundsAsItIsWrittenNow(string name, string song, int written)
    {
        var score = name == "arpeggio" ? WithExact(song, 1440, 0, 1) : WithExact(song, 1440, 0);

        ApplyThenUndo(score, Command(name), () =>
        {
            Assert.All(Exact(score), Assert.Null);
            Assert.Equal((0L, (long)written), Sounds(score)[0]);
        });
    }

    [Theory]
    [InlineData(":4 5.6 -.6 r r |", 0, Duration.Sixteenth, 1200)]
    [InlineData(":4 5.6 -.6 r r |", 0, Duration.Half, 2880)]
    [InlineData(":4 r r r 5.6 | -.6 r r r |", 1, Duration.Sixteenth, 1200)]
    public void SecondPieceOfATie_GetsANewLength_TheFirstNoteLosesItsExactLength(string song, int bar, Duration duration, int written)
    {
        var score = WithExact(song, 1440, 0);
        var position = bar == 0 ? Beat(0, 1) : Beat(1, 0);

        ApplyThenUndo(score, new SetLengthCommand([position], duration), () =>
        {
            Assert.All(Exact(score), Assert.Null);
            var sound = Sounds(score)[0];
            Assert.Equal(written, sound.End - sound.Start);
        });
    }

    [Fact]
    public void ANotePushedOverTheBarLine_KeepsItsExactLength()
    {
        var score = WithExact(":4 5.6 7.6 8.6 9.6 |", 240, 0, 3);

        ApplyThenUndo(score, new DotCommand([Beat(0, 0)], 1), () =>
        {
            Assert.Equal([null, null, null, 240, null], Exact(score));
            Assert.Equal((3360L, 3600L), Sounds(score)[^1]);
        });
    }

    [Fact]
    public void ANoteMovedOverTheBarLine_KeepsItsExactLength()
    {
        var score = WithExact(":4 r r r 5.6 | r r r r |", 240, 0);
        var items = Items(Beat(0, 3), Beat(1, 0), Beat(1, 1), Beat(1, 2), Beat(1, 3));

        ApplyThenUndo(score, new DisplaceCommand(items, 480, DisplaceEdge.Cut), () =>
        {
            Assert.Equal([240, null], Exact(score));
            Assert.Equal((3360L, 3600L), Sounds(score)[0]);
        });
    }

    [Fact]
    public void ANoteThatWrapsRound_SoundsAsWrittenInBothPlaces()
    {
        var score = WithExact(":4 r r r 5.6 |", 1440, 0);
        var items = Items(Beat(0, 0), Beat(0, 1), Beat(0, 2), Beat(0, 3));

        ApplyThenUndo(score, new DisplaceCommand(items, 480, DisplaceEdge.Wrap), () =>
        {
            Assert.Equal([null, null], Exact(score));
            Assert.Equal([(0L, 480L), (3360L, 3840L)], Sounds(score));
        });
    }

    [Theory]
    [InlineData(":4 5.6 5.6 r r |", "tie")]
    [InlineData(":4 5.6 r r r |", "tie")]
    [InlineData(":4 5.6 5.6 r r |", "join")]
    public void TiedOrJoined_TheSoundLastsAsLongAsWritten(string song, string name)
    {
        var score = WithExact(song, 912, 0);
        foreach (var note in ScoreFacts.AllNotes(score))
        {
            NotePerformances.Set(note, new NotePerformance(LengthTicks: 912));
        }

        IEditCommand command = name == "tie" ? new TieCommand([Beat(0, 1)]) : new JoinCommand([Beat(0, 0), Beat(0, 1)]);

        ApplyThenUndo(score, command, () => Assert.Equal([(0L, 1920L)], Sounds(score)));
    }

    [Theory]
    [InlineData("untie")]
    [InlineData("delete")]
    [InlineData("fret")]
    public void TieTakenOff_TheFirstNoteSoundsAsWritten(string name)
    {
        var score = WithExact(":2 5.6 :4 -.6 r |", 2800, 0);
        int stringNumber = (int)ScoreFacts.AllNotes(score).First().String;
        IEditCommand command = name switch
        {
            "untie" => new UntieCommand([Beat(0, 1)]),
            "delete" => DeleteBeatsCommand.LeaveRests([Beat(0, 1)]),
            _ => new SetFretCommand(Beat(0, 1), stringNumber, 7),
        };

        ApplyThenUndo(score, command, () => Assert.Equal((0L, 1920L), Sounds(score)[0]));
    }

    [Fact]
    public void ThreeNotesOverTwoBarLines_UntiedAtTheThird_TheFirstLosesItsExactLength()
    {
        var score = WithExact(":1 5.6 | -.6 | -.6 |", 2800, 0);

        ApplyThenUndo(score, new UntieCommand([Beat(2, 0)]), () => Assert.Equal([(0L, 7680L), (7680L, 11520L)], Sounds(score)));
    }
}
