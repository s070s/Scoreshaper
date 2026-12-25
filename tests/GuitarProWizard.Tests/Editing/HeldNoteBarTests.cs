using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Commands that only add rests: a note held over a bar line into the next bar is struck again, and Undo gives its tie back.</summary>
public class HeldNoteBarTests
{
    private const string Guitar = "\\title \"T\" . \\track \"G\" ";
    private const string Piano = "\\title \"T\" . \\track \"P\" \\instrument piano \\tuning piano ";

    private static Note FirstNote(Score score, int bar) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0].Notes[0];

    /// <summary>The song with the first note of each of these bars held from the note before it.</summary>
    private static Score Held(string alphaTex, params int[] bars)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        foreach (int bar in bars)
        {
            FirstNote(score, bar).IsTieDestination = true;
        }

        BarRules.Finish(ScoreFacts.AllBars(score));
        Assert.All(bars, bar => Assert.NotNull(FirstNote(score, bar).TieOrigin));
        return score;
    }

    [Theory]
    [InlineData(Guitar + "\\ts 3 4 :4 1.6 2.6 3.6 | 3.6 2.6 3.6 | :8 3.6{tu 3} 3.6{tu 3} 3.6{tu 3} :4 1.6 2.6 | \\ts 2 4 2.6 4.6 |", 4)]
    [InlineData(Guitar + "\\ts 4 4 :4 1.6 2.6 3.6 4.6 | 4.6 2.6 3.6 4.6 | :8 3.6{tu 3} 3.6{tu 3} 3.6{tu 3} :4 1.6 2.6 3.6 | \\ts 2 4 3.6 4.6 |", 5)]
    [InlineData(Piano + "\\ts 3 4 :4 c4 d4 e4 | e4 d4 e4 | :8 e4{tu 3} e4{tu 3} e4{tu 3} :4 c4 d4 | \\ts 2 4 d4 f4 |", 4)]
    [InlineData(Piano + "\\ts 4 4 :4 c4 d4 e4 f4 | f4 d4 e4 f4 | :8 e4{tu 3} e4{tu 3} e4{tu 3} :4 c4 d4 e4 | \\ts 2 4 e4 f4 |", 5)]
    public void ALongerTimeSignatureThatLeavesTheNotes_GivesEveryTieBackOnUndo(string song, int beats)
    {
        var score = Held(song, 1, 3);

        var result = new TimeSignatureCommand(0, beats, 4).Apply(score);

        Assert.StartsWith("The notes stay where they were:", result.Message);
        Assert.False(FirstNote(score, 1).IsTieDestination);
        Assert.Null(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Last(beat => beat.Notes.Count > 0).Notes[0].TieDestination);
        Assert.False(FirstNote(score, 3).IsTieDestination);
        EditTestHelper.AssertUndoAndRedo(Held(song, 1, 3), new TimeSignatureCommand(0, beats, 4));
    }

    /// <summary>As an opened file can be: a note held over a whole bar of rest, and a bend curve that finishing would reshape.</summary>
    private static Score AsOpened()
    {
        var score = TestSongs.FromAlphaTex(Guitar + ":1 3.6 | r | 3.6 | :4 1.6 1.6 |");
        var origin = FirstNote(score, 0);
        var held = FirstNote(score, 2);
        held.IsTieDestination = true;
        held.TieOrigin = origin;
        origin.TieDestination = held;
        held.BendType = BendType.Custom;
        foreach (var (offset, value) in new[] { (0, 0), (5, 4), (60, 4) })
        {
            held.AddBendPoint(new BendPoint(offset, value));
        }

        return score;
    }

    [Theory]
    [InlineData("delete")]
    [InlineData("insert")]
    [InlineData("fill-bar")]
    [InlineData("time-signature")]
    public void UndoKeepsAFarTieAndABendCurve_ThatFinishingTheBarsWouldChange(string change)
    {
        IEditCommand command = change switch
        {
            "delete" => new DeleteBarsCommand(3, 3),
            "insert" => new InsertBarsCommand(3, 1, cutsHeldNotes: true),
            "fill-bar" => new FillBarCommand(new BeatPosition(0, 0, 3, 0, 0), Duration.Quarter),
            _ => new TimeSignatureCommand(3, 5, 4),
        };

        EditTestHelper.AssertUndoAndRedo(AsOpened(), command);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    public void PickupTakenAwayOrMadeLonger_SaysTheHeldNoteIsStruck_AndUndoTiesItAgain(int sixteenths)
    {
        const string song = Guitar + "\\ac :4 3.6 | 3.6 2.6 1.6 1.6 |";
        var score = Held(song, 1);

        var result = new PickupBarCommand(sixteenths).Apply(score);

        Assert.Equal("1 held note is struck again after the new rests.", result.Message);
        Assert.Null(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].TieDestination);
        EditTestHelper.AssertUndoAndRedo(Held(song, 1), new PickupBarCommand(sixteenths));
    }

    [Theory]
    [InlineData("fill-bar")]
    [InlineData("fill-rests")]
    [InlineData("fix-lengths")]
    public void RestsInAShortBar_SayTheHeldNoteIsStruck_AndUndoTiesItAgain(string tool)
    {
        const string song = Guitar + ":4 1.6 1.6 1.6 1.6 | 3.6 3.6 | 3.6 2.6 1.6 1.6 |";
        IEditCommand Command(Score score) => tool switch
        {
            "fill-bar" => new FillBarCommand(new BeatPosition(0, 0, 1, 0, 0), Duration.Quarter),
            "fill-rests" => new FillRestsCommand([new SelectedItem(new BeatPosition(0, 0, 1, 0, 0), null)]),
            _ => new FixBarLengthsCommand(SongCheck.BarLengths(score)),
        };
        var score = Held(song, 2);

        var result = Command(score).Apply(score);

        Assert.Equal("1 held note is struck again after the new rests.", result.Message);
        Assert.Null(score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[1].Notes[0].TieDestination);
        var again = Held(song, 2);
        EditTestHelper.AssertUndoAndRedo(again, Command(again));
    }

    private static IEditCommand EditBesideTheHeldNote(string change)
    {
        var lastBar = new BeatPosition(0, 0, 3, 0, 0);
        return change switch
        {
            "type-a-note" => new SetFretCommand(lastBar, 1, 5),
            "type-on-the-held-beat" => new SetFretCommand(new BeatPosition(0, 0, 2, 0, 0), 2, 5),
            "type-between" => new SetFretCommand(new BeatPosition(0, 0, 1, 0, 0), 2, 5),
            "length" => new SetLengthCommand([lastBar], Duration.Eighth),
            "delete" => new DeleteBarsCommand(3, 3),
            "insert" => new InsertBarsCommand(3, 1, cutsHeldNotes: true),
            "fill-rests" => new FillRestsCommand([new SelectedItem(lastBar, null)]),
            _ => new TimeSignatureCommand(3, 5, 4),
        };
    }

    private static string Curve(Note note) => $"{note.BendType} {string.Join(" ", note.BendPoints!.Select(point => $"{point.Offset}:{point.Value}"))}";

    [Theory]
    [InlineData("type-a-note")]
    [InlineData("type-on-the-held-beat")]
    [InlineData("type-between")]
    [InlineData("length")]
    [InlineData("delete")]
    [InlineData("insert")]
    [InlineData("fill-rests")]
    [InlineData("time-signature")]
    public void AnEditBesideAFarTieAndABendCurve_KeepsBoth(string change)
    {
        var score = AsOpened();
        var origin = FirstNote(score, 0);
        var held = FirstNote(score, 2);
        string curve = Curve(held);

        var result = EditBesideTheHeldNote(change).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.True(held.IsTieDestination);
        Assert.Same(origin, held.TieOrigin);
        Assert.Same(held, origin.TieDestination);
        Assert.Equal(curve, Curve(held));
        EditTestHelper.AssertUndoAndRedo(AsOpened(), EditBesideTheHeldNote(change));
    }

    [Theory]
    [InlineData("delete-the-start", "")]
    [InlineData("insert-a-bar-between", "1 held note was cut where the new bar went in (")]
    public void AFarTieWhoseStartGoesOrIsPartedByANewBar_DoesNotComeBack(string change, string message)
    {
        IEditCommand command = change == "delete-the-start" ? new DeleteBarsCommand(0, 0) : new InsertBarsCommand(1, 1, cutsHeldNotes: true);
        var score = AsOpened();
        var held = FirstNote(score, 2);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.StartsWith(message, result.Message);
        Assert.False(held.IsTieDestination);
        Assert.Null(held.TieOrigin);
    }

    [Fact]
    public void AHeldDrumHitWhoseStartBecomesAnotherDrum_IsStruck()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"D\" \\instrument percussion :4 36 36 38 38 |");
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        var held = beats[1].Notes[0];
        held.IsTieDestination = true;
        BarRules.Finish(ScoreFacts.AllBars(score));
        Assert.Same(beats[0].Notes[0], held.TieOrigin);
        int snare = (int)beats[2].Notes[0].PercussionArticulation;
        var change = new TestEditCommand(0, 0, 0, beat => beat.Notes[0].PercussionArticulation = snare, "Another drum");

        Assert.True(change.Apply(score).Success);

        Assert.False(held.IsTieDestination);
        Assert.Null(held.TieOrigin);
    }
}
