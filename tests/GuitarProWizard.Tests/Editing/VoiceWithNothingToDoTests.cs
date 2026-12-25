using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Close gaps, Lengthen into gaps and Half/Double time over several voices: a voice with nothing to do is left out, not a reason to refuse.</summary>
public class VoiceWithNothingToDoTests
{
    private const string TwoTracks = "\\title \"T\" . \\track \"A\" :4 1.6 r 3.6.2 | \\track \"B\" :4 5.6 5.6 5.6 5.6 |";
    private const string FullBars = "\\title \"T\" . \\track \"A\" :4 1.6 2.6 3.6 :8 4.6 :16 5.6 :32 6.6 :64 7.6 7.6 | \\track \"B\" :4 1.6 2.6 3.6 :8 4.6 :16 5.6 :32 6.6 :64 7.6 7.6 |";

    private static List<SelectedItem> Beats(int track, params int[] beats) => [.. beats.Select(beat => new SelectedItem(new BeatPosition(track, 0, 0, 0, beat), null))];

    private static List<int> Lengths(Score score, int track) => [.. score.Tracks[track].Staves[0].Bars[0].Voices[0].Beats.Select(beat => (int)beat.Duration)];

    private static EditResult ApplyWithUndo(Score score, IEditCommand command)
    {
        EditTestHelper.AssertUndoAndRedo(score, command);
        return command.Apply(score);
    }

    [Fact]
    public void CloseGaps_ClosesTheTrackWithRests_AndSaysWhichOneDidNotMove()
    {
        var score = TestSongs.FromAlphaTex(TwoTracks);

        var result = ApplyWithUndo(score, new CloseGapsCommand([.. Beats(0, 0, 1, 2), .. Beats(1, 0, 1, 2, 3)]));

        Assert.True(result.Success, result.Message);
        Assert.Equal("A moved 1 beat earlier, B did not move.", result.Message);
        Assert.Equal([4, 2, 4], Lengths(score, 0));
        Assert.Equal([4, 4, 4, 4], Lengths(score, 1));
    }

    [Fact]
    public void LengthenIntoGaps_LengthensTheTrackWithRests_AndLeavesTheOther()
    {
        var score = TestSongs.FromAlphaTex(TwoTracks);

        var result = ApplyWithUndo(score, new LengthenIntoGapsCommand([.. Beats(0, 0), .. Beats(1, 0, 1, 2, 3)]));

        Assert.True(result.Success, result.Message);
        Assert.Equal([2, 2], Lengths(score, 0));
        Assert.Equal([4, 4, 4, 4], Lengths(score, 1));
    }

    [Fact]
    public void DoubleTime_AVoiceWithNoLengthThatCanBeWrittenIsLeftOutAndNamed()
    {
        var score = TestSongs.FromAlphaTex(FullBars);

        var result = ApplyWithUndo(score, new HalfDoubleCommand([.. Beats(0, 0), .. Beats(1, 6, 7)], false));

        Assert.True(result.Success, result.Message);
        Assert.Contains("Skipped 2 beats", result.Message);
        Assert.Equal(8, Lengths(score, 0)[0]);
        Assert.Equal([4, 4, 4, 8, 16, 32, 64, 64], Lengths(score, 1));
    }

    [Fact]
    public void DoubleTime_NamesTheSkippedBeatsOfAllVoicesInOneReport()
    {
        var score = TestSongs.FromAlphaTex(FullBars);

        var result = new HalfDoubleCommand([.. Beats(0, 0, 7), .. Beats(1, 0, 7)], false).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.StartsWith("Skipped 2 beats", result.Message);
    }

    [Fact]
    public void AllVoicesWithNothingToDo_AreRefused()
    {
        var score = TestSongs.FromAlphaTex(TwoTracks);
        var before = EditTestHelper.SavedContent(score);

        var result = new CloseGapsCommand([.. Beats(1, 0, 1, 2, 3)]).Apply(score);

        Assert.Equal("The selection has no rests to close.", result.Message);
        Assert.False(result.Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }
}
