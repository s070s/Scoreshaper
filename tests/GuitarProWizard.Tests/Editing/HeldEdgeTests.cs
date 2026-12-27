using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>
/// The tools that keep the first beat of their range in its place, and a new time signature: a note held over an edge of the changed bars stays held,
/// or is struck again and counted.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class HeldEdgeTests
{
    private const string Header = "\\title \"T\" . ";

    // Bar 2 (index 1) begins with the note held from bar 1.
    private const string HeldIntoBarTwo = Header + "\\track \"A\" :4 1.6 2.6 3.6 6.6 | -.6 r 7.6 r | r.1 | r.1 |";

    // Two bars of 4/4 and a note held into the 3/4 bar behind them.
    private const string HeldBehindTheRun = Header + "\\track \"A\" :4 1.6 2.6 3.6 4.6 | 1.6 2.6 3.6 4.6 | \\ts 3 4 -.6 r r |";

    private static Beat BeatAt(Score score, int bar, int beat, int track = 0) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static Score Song(string alphaTex) => TestSongs.FromAlphaTex(alphaTex);

    private static List<SelectedItem> WholeBar(int bar, int beats = 4) =>
        [.. Enumerable.Range(0, beats).Select(beat => new SelectedItem(new BeatPosition(0, 0, bar, 0, beat), null))];

    private static void AssertHeld(Note note)
    {
        Assert.True(note.IsTieDestination);
        Assert.NotNull(note.TieOrigin);
    }

    [Theory]
    [InlineData("", ":4 1.6 2.6 3.6 4.6", ":4 1.5 2.5 3.5 4.5", ":4 -.5 2.5 3.5 4.5", 3, 4)]
    [InlineData("\\ts 3 4 ", ":4 1.6 2.6 3.6", ":4 1.5 2.5 3.5", ":4 -.5 2.5 3.5", 4, 4)]
    public void ANewTimeSignature_LaysOutTheNotes_WithANoteOfAnotherTrackHeldIntoItsFirstBar(
        string signature, string top, string bottom, string held, int beats, int unit)
    {
        string song = Header + $"\\track \"A\" {signature}{top} | {top} | {top} | \\track \"B\" {signature}{bottom} | {held} | {bottom} |";
        var score = Song(song);

        var result = new TimeSignatureCommand(1, beats, unit).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain("stay where they were", result.Message ?? "", StringComparison.Ordinal);
        AssertHeld(BeatAt(score, 1, 0, track: 1).Notes[0]);
        Assert.Equal(beats, (int)score.MasterBars[1].TimeSignatureNumerator);
        Assert.All(Enumerable.Range(1, score.MasterBars.Count - 1), index =>
            Assert.Equal(beats * 960, BarRules.WrittenLength(score.Tracks[0].Staves[0].Bars[index].Voices[0])));
        EditTestHelper.AssertUndoAndRedo(Song(song), new TimeSignatureCommand(1, beats, unit));
    }

    [Fact]
    public void ANoteHeldOutOfTheRun_StaysHeld_WhenTheMusicStillEndsRightBeforeIt()
    {
        var score = Song(HeldBehindTheRun);

        var result = new TimeSignatureCommand(0, 2, 4).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(5, score.MasterBars.Count);
        AssertHeld(BeatAt(score, 4, 0).Notes[0]);
        Assert.DoesNotContain("struck again", result.Message ?? "", StringComparison.Ordinal);
        EditTestHelper.AssertUndoAndRedo(Song(HeldBehindTheRun), new TimeSignatureCommand(0, 2, 4));
    }

    [Fact]
    public void ANoteHeldOutOfTheRun_IsStruckAndCounted_WhenRestsComeBeforeIt()
    {
        var score = Song(HeldBehindTheRun);

        var result = new TimeSignatureCommand(0, 3, 4).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(4, score.MasterBars.Count);
        Assert.False(BeatAt(score, 3, 0).Notes[0].IsTieDestination);
        Assert.Contains("1 held note is struck again after the changed bars (A).", result.Message, StringComparison.Ordinal);
        EditTestHelper.AssertUndoAndRedo(Song(HeldBehindTheRun), new TimeSignatureCommand(0, 3, 4));
    }

    [Theory]
    [InlineData(":4 1.6 2.6 3.6 | -.6 r |", 3, false)]
    [InlineData(":4 1.6 2.6 3.6 4.6 | -.6 r |", 4, true)]
    public void ArrangeIntoBars_WithAddedBars_KeepsTheNoteHeld_OnlyWhenTheMusicReachesIt(string bars, int beats, bool stays)
    {
        string song = Header + "\\track \"A\" \\ts 2 4 " + bars;
        var score = Song(song);

        var result = new ArrangeIntoBarsCommand(WholeBar(0, beats)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(3, score.MasterBars.Count);
        Assert.Equal(stays, BeatAt(score, 2, 0).Notes[0].IsTieDestination);
        Assert.Equal(!stays, (result.Message ?? "").Contains("struck again", StringComparison.Ordinal));
        EditTestHelper.AssertUndoAndRedo(Song(song), new ArrangeIntoBarsCommand(WholeBar(0, beats)));
    }

    private static IEditCommand Tool(string tool, List<SelectedItem> items) => tool switch
    {
        "repeat" => new RepeatSelectedCommand(items, 1),
        "half" => new HalfDoubleCommand(items, halfTime: true),
        "double" => new HalfDoubleCommand(items, halfTime: false),
        "close" => new CloseGapsCommand(items),
        "lengthen" => new LengthenIntoGapsCommand(items),
        "arrange" => new ArrangeIntoBarsCommand(items),
        "displace" => new DisplaceCommand(items, 960, DisplaceEdge.Wrap),
        _ => new RetrogradeCommand(items),
    };

    [Theory]
    [InlineData("repeat")]
    [InlineData("half")]
    [InlineData("double")]
    [InlineData("close")]
    [InlineData("lengthen")]
    [InlineData("arrange")]
    public void ATool_OnABarThatBeginsWithAHeldNote_WorksAndTheNoteStaysHeld(string tool)
    {
        var score = Song(HeldIntoBarTwo);

        var result = Tool(tool, WholeBar(1)).Apply(score);

        Assert.True(result.Success, result.Message);
        AssertHeld(BeatAt(score, 1, 0).Notes[0]);
        Assert.Same(BeatAt(score, 0, 3).Notes[0], BeatAt(score, 1, 0).Notes[0].TieOrigin);
        EditTestHelper.AssertUndoAndRedo(Song(HeldIntoBarTwo), Tool(tool, WholeBar(1)));
    }

    [Fact]
    public void RepeatSelectedThreeTimes_HoldsOnlyTheFirstCopy()
    {
        var score = Song(HeldIntoBarTwo);

        var result = new RepeatSelectedCommand(WholeBar(1, 1), 3).Apply(score);

        Assert.True(result.Success, result.Message);
        var tied = Enumerable.Range(0, 4).Select(beat => BeatAt(score, 1, beat).Notes[0].IsTieDestination);
        Assert.Equal([true, false, false, false], tied);
        EditTestHelper.AssertUndoAndRedo(Song(HeldIntoBarTwo), new RepeatSelectedCommand(WholeBar(1, 1), 3));
    }

    [Theory]
    [InlineData("displace")]
    [InlineData("retrograde")]
    public void DisplacementAndRetrograde_StillRefuseATieIntoTheSelection(string tool)
    {
        var result = Tool(tool, WholeBar(1)).Apply(Song(HeldIntoBarTwo));

        Assert.False(result.Success);
        Assert.Contains("A tied note", result.Message, StringComparison.Ordinal);
    }

    /// <summary>A note held over a rest into the second beat of bar 2, as an opened file can have it.</summary>
    private static Score HeldOverARest()
    {
        var score = Song(Header + "\\track \"A\" :4 1.6 2.6 3.6 6.6 | r 7.6 r r |");
        var origin = BeatAt(score, 0, 3).Notes[0];
        var held = BeatAt(score, 1, 1).Notes[0];
        held.Fret = origin.Fret;
        held.IsTieDestination = true;
        held.TieOrigin = origin;
        origin.TieDestination = held;
        BarRules.Finish(ScoreFacts.AllBars(score));
        Assert.NotNull(held.TieOrigin);
        return score;
    }

    [Fact]
    public void ATimeSignatureThatCannotBeLaidOut_SaysSoWithoutSpeakingOfASelection()
    {
        var result = new TimeSignatureCommand(1, 5, 4).Apply(HeldOverARest());

        Assert.True(result.Success, result.Message);
        Assert.Equal("The notes stay where they were: they could not be laid out in 5/4 bars.", result.Message);
    }
}
