using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Tests.Editing;

public class RepeatSelectedCommandTests
{
    private const string Header = "\\title \"T\" . ";
    private const string TwoBars = Header + "\\track \"A\" :4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 |";
    private const string TwoTracks = TwoBars + " \\track \"B\" :4 1.5 1.5 1.5 1.5 | 2.5 2.5 2.5 2.5 |";

    private static RepeatSelectedCommand Repeat(int count, int firstBar, int firstBeat, int lastBar, int lastBeat, int track = 0)
    {
        var selected = new List<SelectedItem>();
        for (int bar = firstBar; bar <= lastBar; bar++)
        {
            int from = bar == firstBar ? firstBeat : 0;
            int to = bar == lastBar ? lastBeat : 3;
            selected.AddRange(Enumerable.Range(from, to - from + 1).Select(beat => new SelectedItem(new BeatPosition(track, 0, bar, 0, beat), null)));
        }

        return new RepeatSelectedCommand(selected, count);
    }

    /// <summary>One list per bar of the track: the fret of each beat ("r" for a rest), then a check that the bar holds exactly its time signature.</summary>
    private static List<List<string>> Bars(Score score, int track = 0) =>
        [.. score.Tracks[track].Staves[0].Bars.Select(bar => bar.Voices[0].Beats.Select(beat => beat.Notes.Count == 0 ? "r" : $"{(int)beat.Notes[0].Fret}").ToList())];

    private static void AssertEveryBarIsFull(Score score) => Assert.Empty(BarRules.FindLengthProblems(score));

    [Fact]
    public void OneCopyOfABarGoesStraightAfterIt_LaterMusicMovesOn_AndABarIsAdded()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);

        Assert.True(Repeat(1, 0, 0, 0, 3).Apply(score).Success);

        Assert.Equal([["1", "2", "3", "4"], ["1", "2", "3", "4"], ["5", "6", "7", "8"]], Bars(score));
        Assert.Equal(3, score.MasterBars.Count);
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void SeveralCopiesOfSomeBeats_AreRepeatedInOrder_AndTheMusicAfterThemKeepsItsOrderAcrossTheBarLines()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);

        Assert.True(Repeat(2, 0, 1, 0, 2).Apply(score).Success);

        Assert.Equal([["1", "2", "3", "2"], ["3", "2", "3", "4"], ["5", "6", "7", "8"]], Bars(score));
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void TheMostCopies_AreWrittenCorrectly_AndACountOutsideOneToSixtyFourIsRefusedWithNothingChanged()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(Repeat(64, 0, 0, 0, 0).Apply(score).Success);

        var frets = ScoreFacts.AllNotes(score).Select(note => (int)note.Fret).ToList();
        Assert.Equal(Enumerable.Repeat(1, 65).Concat([2, 3, 4, 5, 6, 7, 8]), frets);
        Assert.Equal(18, score.MasterBars.Count);
        AssertEveryBarIsFull(score);

        var untouched = TestSongs.FromAlphaTex(TwoBars);
        before = EditTestHelper.SavedContent(untouched);
        Assert.Equal("Repeat the selection 1 to 64 times.", Repeat(0, 0, 0, 0, 0).Apply(untouched).Message);
        Assert.Equal("Repeat the selection 1 to 64 times.", Repeat(65, 0, 0, 0, 0).Apply(untouched).Message);
        Assert.Equal(before, EditTestHelper.SavedContent(untouched));
    }

    [Fact]
    public void TheCopiesKeepPitchStringFretLengthAndMidiValues_NoteByNote()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"A\" :8 3.5 5.4 :4 7.3 r.2 |");
        var first = ScoreFacts.AllNotes(score).First();
        NotePerformances.Set(first, new NotePerformance(Velocity: 91));
        var originals = ScoreFacts.AllNotes(score).Select(note => (note.String, note.Fret, note.RealValue)).ToList();

        Assert.True(Repeat(1, 0, 0, 0, 2).Apply(score).Success);

        var notes = ScoreFacts.AllNotes(score).ToList();
        Assert.Equal(6, notes.Count);
        Assert.Equal(originals.Concat(originals), notes.Select(note => (note.String, note.Fret, note.RealValue)));
        Assert.Equal(91, NotePerformances.Get(notes[0])!.Velocity);
        Assert.Equal(91, NotePerformances.Get(notes[3])!.Velocity);
        Assert.Equal([(int)Duration.Eighth, (int)Duration.Eighth, (int)Duration.Quarter, (int)Duration.Eighth, (int)Duration.Eighth, (int)Duration.Quarter],
            score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Where(beat => beat.Notes.Count > 0).Select(beat => (int)beat.Duration));
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void OnlyTheSelectedTrackMoves_AndTheAddedBarIsInEveryTrack()
    {
        var score = TestSongs.FromAlphaTex(TwoTracks);

        Assert.True(Repeat(1, 0, 0, 0, 3).Apply(score).Success);

        Assert.Equal([["1", "2", "3", "4"], ["1", "2", "3", "4"], ["5", "6", "7", "8"]], Bars(score));
        Assert.Equal([["1", "1", "1", "1"], ["2", "2", "2", "2"], ["r"]], Bars(score, 1));
        AssertEveryBarIsFull(score);
    }

    [Fact]
    public void UndoRestoresTheSongExactly_AndRedoWritesTheSame()
    {
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(TwoBars), Repeat(3, 0, 1, 1, 0));
        EditTestHelper.AssertRedoRepeatsApply(TestSongs.FromAlphaTex(TwoBars), Repeat(3, 0, 1, 1, 0));

        var score = TestSongs.FromAlphaTex(TwoBars);
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);
        Assert.True(history.Do(Repeat(2, 0, 0, 0, 3)).Success);
        Assert.Equal(1, history.UndoSteps);
        Assert.True(history.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal(2, score.MasterBars.Count);
    }

    [Fact]
    public void ATupletAfterTheSelectionRefusesTheWholeChange_AndNothingChanges()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"A\" :4 1.6 2.6 3.6 4.6 | :8 5.6 {tu 3} 6.6 {tu 3} 7.6 {tu 3} r.4 r.2 |");
        var before = EditTestHelper.SavedContent(score);

        var result = Repeat(1, 0, 0, 0, 3).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("A tuplet in bar 2 cannot be repeated, so nothing was changed: leave it out of the selection, or make its notes plain first.", result.Message);
        Assert.Equal(2, score.MasterBars.Count);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.False(new RepeatSelectedCommand([], 1).Apply(score).Success);
    }
}
