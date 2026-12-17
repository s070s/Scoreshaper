using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Delete on a note leaves a rest of exactly the same length; no delete merges, splits or resizes a rest next to it.</summary>
public class DeleteKeepsLengthsTests
{
    private const string Tempo = "\\tempo 120 ";

    /// <summary>Length of a beat as written: duration, dots and tuplet.</summary>
    private sealed record BeatLength(Duration Duration, double Dots, double TupletNumerator, double TupletDenominator);

    private static SelectedItem Whole(int beat) => new(new BeatPosition(0, 0, 0, 0, beat), null);

    private static SelectedItem NoteOf(Score score, int beat) => new(new BeatPosition(0, 0, 0, 0, beat), (int)VoiceOf(score).Beats[beat].Notes[0].String);

    private static Voice VoiceOf(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0];

    private static List<BeatLength> Lengths(Score score) =>
        VoiceOf(score).Beats.Select(beat => new BeatLength(beat.Duration, beat.Dots, beat.TupletNumerator, beat.TupletDenominator)).ToList();

    private static Score Open(string bar) => TestSongs.FromAlphaTex(Tempo + ". " + bar);

    private static void AssertSameLengthsAndRests(Score score, List<BeatLength> before, params int[] restBeats)
    {
        Assert.Equal(before, Lengths(score));
        foreach (int index in restBeats)
        {
            var beat = VoiceOf(score).Beats[index];
            Assert.True(beat.IsRest, $"beat {index} should be a rest");
            Assert.False(beat.IsEmpty, $"beat {index} should be a rest, not empty space");
        }
    }

    [Fact]
    public void Delete_ANoteBetweenRests_LeavesThreeRestsOfTheOldLengths()
    {
        var score = Open(":4 r.4 0.6.8 r.8 r.2 |");
        var before = Lengths(score);

        var result = new DeleteSelectionCommand([Whole(1)]).Apply(score);

        Assert.True(result.Success, result.Message);
        AssertSameLengthsAndRests(score, before, 0, 1, 2, 3);
    }

    [Fact]
    public void Delete_ANoteChosenByItsKey_BecomesARestOfTheSameLength_AndUndoBringsItBack()
    {
        var score = Open(":4 r 0.6.2 r.4 |");
        var before = Lengths(score);
        var saved = EditTestHelper.SavedContent(score);
        var history = new EditHistory(score);

        var result = history.Do(new DeleteSelectionCommand([NoteOf(score, 1)]));

        Assert.True(result.Success, result.Message);

        AssertSameLengthsAndRests(score, before, 0, 1, 2);
        history.Undo();
        Assert.Equal(saved, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Delete_ASelectionOfNotes_LeavesRestsOfTheSameLengths()
    {
        var score = Open(":4 0.6 2.6.8 3.6.8 5.6.4 r.4 |");
        var before = Lengths(score);

        Assert.True(new DeleteSelectionCommand([Whole(0), Whole(1), Whole(2), NoteOf(score, 3)]).Apply(score).Success);

        AssertSameLengthsAndRests(score, before, 0, 1, 2, 3, 4);
    }

    [Fact]
    public void Delete_ANoteNextToADottedRest_KeepsTheDottedRest_AndTheNoteLength()
    {
        var score = Open(":4 0.6 r.4 {d} 3.6.8 5.6.4 |");
        var before = Lengths(score);

        Assert.True(new DeleteSelectionCommand([Whole(2)]).Apply(score).Success);

        AssertSameLengthsAndRests(score, before, 1, 2);
        Assert.Equal(1, VoiceOf(score).Beats[1].Dots);
        Assert.Equal(4, VoiceOf(score).Beats.Count);

        Assert.True(new DeleteSelectionCommand([Whole(0)]).Apply(score).Success);
        AssertSameLengthsAndRests(score, before, 0, 1, 2);
    }

    [Fact]
    public void Delete_ANoteInATuplet_KeepsTheTupletLength()
    {
        var score = Open(":8 1.6 {tu 3} 2.6 {tu 3} 3.6 {tu 3} r.4 r.2 |");
        var before = Lengths(score);

        Assert.True(new DeleteSelectionCommand([Whole(1)]).Apply(score).Success);

        AssertSameLengthsAndRests(score, before, 1, 3, 4);
        Assert.Equal(3, VoiceOf(score).Beats[1].TupletNumerator);
    }

    [Fact]
    public void Delete_ASelectionOfNotesAndRests_NotesBecomeRestsOfTheirLength_RestsBecomeSpace_NothingMerges()
    {
        var score = Open(":4 0.6 r 2.6.4 {d} r.8 |");
        var before = Lengths(score);
        var starts = VoiceOf(score).Beats.Select(beat => beat.PlaybackStart).ToList();

        var result = new DeleteSelectionCommand([Whole(0), Whole(1), Whole(2), Whole(3)]).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(before, Lengths(score));
        Assert.Equal(starts, VoiceOf(score).Beats.Select(beat => beat.PlaybackStart).ToList());
        Assert.True(VoiceOf(score).Beats[0].IsRest && !VoiceOf(score).Beats[0].IsEmpty);
        Assert.True(VoiceOf(score).Beats[2].IsRest && !VoiceOf(score).Beats[2].IsEmpty);
        Assert.True(VoiceOf(score).Beats[1].IsEmpty);
        Assert.True(VoiceOf(score).Beats[3].IsEmpty);
    }

    [Fact]
    public void Delete_ASelectionWithNotesAndAnEmptySpace_IsNotRefused()
    {
        var score = Open(":4 0.6 r 2.6 3.6 |");
        Assert.True(new DeleteSelectionCommand([Whole(1)]).Apply(score).Success);
        var before = Lengths(score);

        var result = new DeleteSelectionCommand([Whole(0), Whole(1), Whole(2)]).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(before, Lengths(score));
        Assert.True(VoiceOf(score).Beats[0].IsRest);
        Assert.True(VoiceOf(score).Beats[2].IsRest);
    }
}
