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
}
