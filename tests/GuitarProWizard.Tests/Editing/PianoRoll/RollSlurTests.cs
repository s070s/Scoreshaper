using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing.Stage3;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A slur stays on notes after a delete, a move, a drawn note and Join, in the roll as in the score (R5-F01-002).</summary>
[Collection(AlphaTabCollection.Name)]
public class RollSlurTests
{
    private const int Quarter = 960;
    private const string FourAndRests = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | r r r r |";
    private const string TwoBars = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";
    private const string SamePitch = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 7.6 | 5.6 6.6 7.6 8.6 |";
    private const string SamePitchAtEnd = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 7.6 |";
    private const string TiedJoin = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 :16 7.6 8.6 :8 9.6 :4 1.6 | r.1 |";

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static SelectedItem Item(int bar, int beat) => new(new BeatPosition(0, 0, bar, 0, beat), null);

    private static List<Beat> Beats(Score score) => [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)];

    /// <summary>Every slur as "start-end": the ticks where its first and its last beat start.</summary>
    private static string Slurs(Score score)
    {
        var found = new List<string>();
        var beats = Beats(score);
        int first = -1;
        for (int index = 0; index < beats.Count; index++)
        {
            if (beats[index].IsLegatoOrigin)
            {
                first = first < 0 ? index : first;
                continue;
            }

            if (first >= 0)
            {
                found.Add($"{Start(beats[first])}-{Start(beats[index])}");
                first = -1;
            }
        }

        if (first >= 0)
        {
            found.Add($"{Start(beats[first])}-past the end");
        }

        return string.Join(" ", found);
    }

    private static long Start(Beat beat) => (long)Math.Round(beat.Voice.Bar.MasterBar.Start + beat.PlaybackStart);

    private static EditorScreen Slurred(string alphaTex, int firstBar, int firstBeat, int lastBar, int lastBeat)
    {
        var screen = Open(alphaTex);
        Assert.True(screen.Apply(new SlurCommand([Item(firstBar, firstBeat), Item(lastBar, lastBeat)], false)).Success);
        return screen;
    }

    private static List<RollNote> Notes(EditorScreen screen)
    {
        var model = RollModel.Build(screen.Score, 0, 0);
        return [.. model.NotesIn(0, model.Time.SongEnd, 0, 127).OrderBy(note => note.Start)];
    }

    private static void ApplyAndCheckUndo(EditorScreen screen, IEditCommand command)
    {
        var before = EditTestHelper.SavedContent(screen.Score);
        var result = screen.Apply(command);
        Assert.True(result.Success, result.Message);
        var after = Slurs(screen.Score);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.Equal(after, Slurs(screen.Score));
    }

    private static RollChangeCommand Change(IReadOnlyList<SelectedItem> removals, params RollNoteChange[] additions) =>
        new(0, 0, 0, removals, additions, "Change", Quarter);

    [Theory]
    [InlineData("960-2880", 0)]
    [InlineData("0-2880", 1)]
    [InlineData("0-1920", 3)]
    [InlineData("0-960", 2, 3)]
    public void DeletingInTheRoll_LeavesTheSameSlurAsDeletingInTheScore(string expected, params int[] deleted)
    {
        var roll = Slurred(FourAndRests, 0, 0, 0, 3);
        var score = Slurred(FourAndRests, 0, 0, 0, 3);
        var notes = Notes(roll);

        ApplyAndCheckUndo(roll, Change([.. deleted.Select(number => notes[number].Item)]));
        ApplyAndCheckUndo(score, new DeleteSelectionCommand([.. deleted.Select(beat => Item(0, beat))]));

        Assert.Equal(expected, Slurs(score.Score));
        Assert.Equal(expected, Slurs(roll.Score));
    }

    [Fact]
    public void MovingTheLastNoteAway_EndsTheSlurOnTheNoteBefore()
    {
        var screen = Slurred(FourAndRests, 0, 0, 0, 3);
        var last = Notes(screen)[3];

        ApplyAndCheckUndo(screen, Change([last.Item], new RollNoteChange(6 * Quarter, Quarter, Quarter, last.Pitch, last.Item)));

        Assert.Equal("0-1920", Slurs(screen.Score));
    }

    [Fact]
    public void ANoteDrawnInsideASlur_DoesNotCutIt()
    {
        var screen = Slurred("\\title \"T\" . \\track \"G\" :2 5.6 :4 7.6 8.6 | r.1 |", 0, 0, 0, 2);
        var first = Notes(screen)[0];
        var shortened = new RollNoteChange(0, Quarter, Quarter, first.Pitch, first.Item);

        ApplyAndCheckUndo(screen, Change([first.Item], shortened, new RollNoteChange(Quarter, Quarter, Quarter, first.Pitch + 1)));

        Assert.Equal("0-2880", Slurs(screen.Score));
    }

    [Fact]
    public void TheRestButtonOnTheLastSlurredNote_EndsTheSlurOnTheNoteBefore()
    {
        var screen = Slurred(FourAndRests, 0, 0, 0, 3);

        ApplyAndCheckUndo(screen, RestCommand.ToRest([Item(0, 3).Position], Duration.Quarter));

        Assert.Equal("0-1920", Slurs(screen.Score));
    }

    [Theory]
    [InlineData(TwoBars, 0, 0, "0-1920")]
    [InlineData(TwoBars, 0, 2, "")]
    [InlineData(TwoBars, 1, 0, "3840-5760")]
    [InlineData(TwoBars, 1, 2, "")]
    public void JoiningTheLastTwoSlurredNotes_DoesNotRunOnToTheNextNote(string song, int bar, int slurFrom, string expected)
    {
        var screen = Slurred(song, bar, slurFrom, bar, 3);

        ApplyAndCheckUndo(screen, new JoinCommand([Item(bar, 2).Position, Item(bar, 3).Position]));

        Assert.Equal(expected, Slurs(screen.Score));
        Assert.NotEmpty(Stage3Drawing.Symbols(screen.Score));
        Assert.True(SongParts.PrintedSheet(screen.Score, null, new SheetSettings()).PageCount >= 1);
    }

    [Theory]
    [InlineData(0, 2, "0-1920")] // the slur comes into the joined note: it ends on the last tied piece, not on the next note
    [InlineData(2, 4, "960-2400")] // it goes on out of the joined note: the mark is on both tied pieces
    [InlineData(1, 2, "")] // it lay inside the joined notes only: none is left
    public void JoiningIntoTiedPieces_KeepsTheSlurOverTheTie(int from, int to, string expected)
    {
        var screen = Slurred(TiedJoin, 0, from, 0, to);

        ApplyAndCheckUndo(screen, new JoinCommand([Item(0, 1).Position, Item(0, 2).Position]));

        Assert.Equal(expected, Slurs(screen.Score));
    }

    [Theory]
    [InlineData(SamePitch, 0, "0-1920")]
    [InlineData(SamePitch, 2, "")]
    [InlineData(SamePitchAtEnd, 0, "0-1920")]
    [InlineData(SamePitchAtEnd, 2, "")]
    public void JoinInTheRoll_DoesNotRunOnToTheNextNote(string song, int slurFrom, string expected)
    {
        var screen = Slurred(song, 0, slurFrom, 0, 3);
        var notes = Notes(screen);
        var made = RollOperations.Join(screen.Score, RollModel.Build(screen.Score, 0, 0), [notes[2].Item, notes[3].Item]);
        Assert.False(made.IsRefused, made.Refusal);

        ApplyAndCheckUndo(screen, made.Command!);

        Assert.Equal(expected, Slurs(screen.Score));
        Assert.NotEmpty(Stage3Drawing.Symbols(screen.Score));
        Assert.True(SongParts.PrintedSheet(screen.Score, null, new SheetSettings()).PageCount >= 1);
    }
}
