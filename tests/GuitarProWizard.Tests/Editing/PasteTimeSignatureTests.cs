using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Bars pasted from a song in another time signature (R5-U05-004).</summary>
public class PasteTimeSignatureTests
{
    private const string Waltz = "\\title \"W\" . \\ts 3 4 :4 0.6 2.6 3.6 |";
    private const string Common = "\\title \"C\" . :4 0.6 2.6 3.6 5.6 |";

    private static PasteCommand PasteOfFirstBar(string song, BeatPosition cursor)
    {
        var score = TestSongs.FromAlphaTex(song);
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        var items = beats.Select(beat => new SelectedItem(BeatPosition.Of(beat), null)).ToList();
        var copied = ClipboardContent.Copy(score, items, out string problem);
        Assert.Equal("", problem);
        return new PasteCommand(copied!, cursor);
    }

    [Fact]
    public void BarsAddedAtTheEnd_TakeTheCopiedTimeSignature()
    {
        var score = TestSongs.FromAlphaTex(Common);
        var cursor = new BeatPosition(0, 0, 1, 0, 0);

        var result = PasteOfFirstBar(Waltz, cursor).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(3, (int)score.MasterBars[1].TimeSignatureNumerator);
        Assert.Equal(3, score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats.Count);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Common), PasteOfFirstBar(Waltz, cursor));
    }

    [Fact]
    public void ShorterBarsOverExistingBars_SayIt()
    {
        var score = TestSongs.FromAlphaTex(Common);

        var result = PasteOfFirstBar(Waltz, new BeatPosition(0, 0, 0, 0, 0)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("The copied bars are in 3/4 and these bars are in 4/4", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void LongerBarsAreRefused_WithBothTimeSignatures()
    {
        var score = TestSongs.FromAlphaTex(Waltz);

        var result = PasteOfFirstBar(Common, new BeatPosition(0, 0, 0, 0, 0)).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("4/4", result.Message, StringComparison.Ordinal);
        Assert.Contains("3/4", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ATempoMarkOfAWholeBar_GoesWithIt_AndUndoTakesItAway()
    {
        const string fast = "\\title \"F\" \\tempo 90 . :4 0.6 2.6 3.6 5.6 |";
        const string two = "\\title \"C\" . :4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |";
        var score = TestSongs.FromAlphaTex(two);
        var command = PasteOfFirstBar(fast, new BeatPosition(0, 0, 1, 0, 0));

        Assert.True(command.Apply(score).Success);

        Assert.Equal(90, Assert.Single(score.MasterBars[1].TempoAutomations).Value);
        command.Undo(score);
        Assert.Empty(score.MasterBars[1].TempoAutomations);
    }

    [Fact]
    public void ACopiedSilentBar_BringsItsSignature()
    {
        var score = TestSongs.FromAlphaTex(Common);

        var result = PasteOfFirstBar("\\title \"W\" . \\ts 3 4 :4 r r r |", new BeatPosition(0, 0, 1, 0, 0)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(3, (int)score.MasterBars[1].TimeSignatureNumerator);
    }

    [Fact]
    public void ShorterBarsOverAnEmptyBar_SayIt_AndKeepItsSignature()
    {
        var score = TestSongs.FromAlphaTex("\\title \"C\" . r.1 |");

        var result = PasteOfFirstBar(Waltz, new BeatPosition(0, 0, 0, 0, 0)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Contains("The copied bars are in 3/4 and these bars are in 4/4", result.Message, StringComparison.Ordinal);
        Assert.Equal(4, (int)score.MasterBars[0].TimeSignatureNumerator);
        Assert.Empty(BarRules.FindLengthProblems(score));
    }
}
