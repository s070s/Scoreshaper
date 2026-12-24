using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class SelectionTests
{
    // Track 0, bar 0: a two-note chord (alphaTex strings 6 and 5, alphaTab strings 1 and 2), a single note, a rest, a single note. Bar 1: four notes. Track 1: two bars of four notes.
    private const string TwoTracks =
        "\\track \"A\" :4 (0.6 2.5) 3.4 r 5.3 | 1.6 1.6 1.6 1.6 | \\track \"B\" :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 |";

    private static Score Song() => TestSongs.FromAlphaTex(TwoTracks);

    private static Beat BeatAt(Score score, int track, int bar, int beat) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static int[] Beats(Selection selection) => selection.Items.Select(item => item.Position.Beat).ToArray();

    [Fact]
    public void SelectNote_AndSelectBeat_ReplaceTheSelection()
    {
        var score = Song();
        var selection = new Selection();

        selection.SelectNote(BeatAt(score, 0, 0, 1).Notes[0]);
        selection.SelectBeat(BeatAt(score, 0, 0, 0));

        var item = Assert.Single(selection.Items);
        Assert.True(item.IsWholeBeat);
        Assert.Equal(new BeatPosition(0, 0, 0, 0, 0), item.Position);
    }

    [Fact]
    public void Items_TakenBeforeAClick_StillHoldTheOldItems()
    {
        var score = Song();
        var selection = new Selection();
        selection.SelectNote(BeatAt(score, 0, 0, 1).Notes[0]);
        var taken = selection.Items;

        selection.SelectNote(BeatAt(score, 0, 0, 3).Notes[0]);

        Assert.Equal(1, Assert.Single(taken).Position.Beat);
        Assert.Equal([3], Beats(selection));
    }

    [Fact]
    public void ClickNote_SelectsThatNoteThenTheWholeChordThenTheNoteAgain()
    {
        var chord = BeatAt(Song(), 0, 0, 0);
        var lower = chord.Notes.First(note => note.String == 1);
        var selection = new Selection();

        var steps = new List<int?>();
        for (int click = 0; click < 3; click++)
        {
            selection.ClickNote(lower);
            steps.Add(Assert.Single(selection.Items).NoteKey);
        }

        Assert.Equal<int?>([1, null, 1], steps);
    }

    [Fact]
    public void ClickNote_OnAnotherNoteOfTheChordSelectsThatNoteOnly()
    {
        var chord = BeatAt(Song(), 0, 0, 0);
        var selection = new Selection();

        selection.ClickNote(chord.Notes.First(note => note.String == 1));
        selection.ClickNote(chord.Notes.First(note => note.String == 2));

        Assert.Equal(2, Assert.Single(selection.Items).NoteKey);
    }

    [Fact]
    public void Toggle_AddsAndRemovesSeparateElements()
    {
        var score = Song();
        var selection = new Selection();
        selection.SelectBeat(BeatAt(score, 0, 0, 1));

        selection.Toggle(BeatAt(score, 0, 1, 2));
        selection.Toggle(BeatAt(score, 0, 0, 0), BeatAt(score, 0, 0, 0).Notes[0]);
        Assert.Equal(3, selection.Items.Count);

        selection.Toggle(BeatAt(score, 0, 1, 2));
        Assert.Equal(2, selection.Items.Count);
        Assert.DoesNotContain(selection.Items, item => item.Position.Bar == 1);
    }

    [Fact]
    public void CombineByMode_NewReplacesAddJoinsSubtractTakesOut()
    {
        var score = Song();
        var bar1 = Enumerable.Range(0, 2).Select(beat => new SelectedItem(new BeatPosition(0, 0, 1, 0, beat), (int)BeatAt(score, 0, 1, beat).Notes[0].String)).ToList();
        var bar1Last = new SelectedItem(new BeatPosition(0, 0, 1, 0, 3), (int)BeatAt(score, 0, 1, 3).Notes[0].String);
        var selection = new Selection();
        selection.SelectBeat(BeatAt(score, 0, 0, 1));

        selection.Mode = SelectionMode.Add;
        selection.CombineByMode(score, bar1);
        Assert.Equal([1, 0, 1], Beats(selection));

        selection.Mode = SelectionMode.Subtract;
        selection.CombineByMode(score, [bar1[0], bar1Last]);
        Assert.Equal([1, 1], Beats(selection));

        selection.Mode = SelectionMode.New;
        selection.CombineByMode(score, [bar1Last]);
        Assert.Equal(bar1Last, Assert.Single(selection.Items));
    }

    [Fact]
    public void Rectangle_SelectsTheNotesInsideItsTrackBarBeatAndStringRanges()
    {
        var score = Song();
        var selection = new Selection();

        selection.SelectRectangle(score, new SelectionRectangle(0, 0, 0, 0, 0, 1, 1, 2));

        // alphaTab numbers strings from the lowest: beat 0 holds strings 1 and 2; beat 1 is on string 3, outside the range.
        Assert.Equal<int>([0, 0], Beats(selection));
        Assert.Equal<int?>([1, 2], selection.Items.Select(item => item.NoteKey).ToArray());
    }

    [Fact]
    public void Rectangle_WithAddKeepsTheEarlierSelection_AndSkipsRests()
    {
        var score = Song();
        var selection = new Selection();
        selection.SelectBeat(BeatAt(score, 1, 1, 3));

        selection.SelectRectangle(score, new SelectionRectangle(0, 0, 0, 0, 2, 3, 1, 6), add: true);

        // The rest (beat 2) has no string; the note on string 4 (beat 3) joins.
        Assert.Equal(2, selection.Items.Count);
        Assert.Contains(selection.Items, item => item.Position == new BeatPosition(0, 0, 0, 0, 3) && item.NoteKey == 4);
    }

    [Fact]
    public void SelectBars_TakesEveryBeatOfTheBarsInTheTrackRange()
    {
        var score = Song();
        var selection = new Selection();

        selection.SelectBars(score, 0, 1, 1, 1);

        Assert.Equal(8, selection.Items.Count);
        Assert.All(selection.Items, item => Assert.Equal(1, item.Position.Bar));
        Assert.Equal<int>([0, 1], selection.Items.Select(item => item.Position.Track).Distinct().Order().ToArray());
    }

    [Fact]
    public void Range_GrowsAndShrinksWithShift()
    {
        var score = Song();
        var selection = new Selection();

        selection.SelectRange(BeatAt(score, 0, 0, 1), BeatAt(score, 0, 0, 3));
        Assert.Equal<int>([1, 2, 3], Beats(selection));

        selection.ExtendTo(BeatAt(score, 0, 1, 1));
        Assert.Equal(5, selection.Items.Count);

        selection.ExtendTo(BeatAt(score, 0, 0, 1));
        Assert.Equal<int>([1], Beats(selection));

        // A target before the anchor grows the range backwards.
        selection.ExtendTo(BeatAt(score, 0, 0, 0));
        Assert.Equal<int>([0, 1], Beats(selection));
    }

    [Fact]
    public void Range_CanSpanTracks()
    {
        var score = Song();
        var selection = new Selection();

        selection.SelectRange(BeatAt(score, 0, 0, 0), BeatAt(score, 1, 0, 1));

        Assert.Equal(4, selection.Items.Count);
        Assert.Equal<int>([0, 1], selection.Items.Select(item => item.Position.Track).Distinct().Order().ToArray());
    }

    [Fact]
    public void SelectTrack_AndSelectSong_TakeEveryBeat()
    {
        var score = Song();
        var selection = new Selection();

        selection.SelectTrack(score.Tracks[1]);
        Assert.Equal(8, selection.Items.Count);
        Assert.All(selection.Items, item => Assert.Equal(1, item.Position.Track));

        selection.SelectSong(score);
        Assert.Equal(16, selection.Items.Count);
    }

    [Fact]
    public void Refresh_DropsNotesAndBeatsThatWereRemovedFromTheModel()
    {
        var score = Song();
        var selection = new Selection();
        selection.SelectBars(score, 0, 0, 0, 0);
        // A note item next to its whole chord (an older selection could hold both).
        var chordBeat = BeatAt(score, 0, 0, 0);
        selection.Restore(selection.Items.Append(new SelectedItem(BeatPosition.Of(chordBeat), (int)chordBeat.Notes[1].String)).ToList(), selection.Anchor);
        Assert.Equal(5, selection.Items.Count);

        var chord = BeatAt(score, 0, 0, 0);
        chord.Notes.Remove(chord.Notes.Single(note => note.String == 2));
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.RemoveAt(3);
        selection.Refresh(score);

        // The removed note and the removed last beat are gone; the whole chord and the other beats stay.
        Assert.Equal(3, selection.Items.Count);
        Assert.DoesNotContain(selection.Items, item => item.NoteKey is not null);
        Assert.Equal<int>([0, 1, 2], Beats(selection));
    }

    private static SelectedItem NoteItem(Score score, int track, int bar, int beat, int noteIndex) =>
        new(BeatPosition.Of(BeatAt(score, track, bar, beat)), (int)BeatAt(score, track, bar, beat).Notes[noteIndex].String);

    private static SelectedItem RestItem(Score score, int bar, int beat) => new(BeatPosition.Of(BeatAt(score, 0, bar, beat)), null);

    private static Selection BarZeroSelected(Score score)
    {
        var selection = new Selection();
        selection.SelectBars(score, 0, 0, 0, 0);
        return selection;
    }

    [Fact]
    public void Combine_ReplaceMakesTheResultTheSelection()
    {
        var score = Song();
        var selection = BarZeroSelected(score);
        var found = new[] { NoteItem(score, 0, 1, 2, 0), NoteItem(score, 1, 0, 0, 0) };

        string message = selection.Combine(score, found, SelectionCombine.Replace);

        Assert.Equal("", message);
        Assert.Equal(found, selection.Items);
    }

    [Fact]
    public void Combine_ReplaceDropsRepeatedItems_AndKeepsTheOrderOfTheFirstOnes()
    {
        var score = Song();
        var selection = new Selection();
        var single = NoteItem(score, 0, 0, 1, 0);
        var chordLow = NoteItem(score, 0, 0, 0, 0);
        var otherTrack = NoteItem(score, 1, 0, 0, 0);

        selection.Combine(score, [single, chordLow, single, otherTrack, chordLow, otherTrack], SelectionCombine.Replace);

        Assert.Equal([single, chordLow, otherTrack], selection.Items);
    }

    [Fact]
    public void Combine_AddJoinsNoteByNote_AndKeepsNothingTwice()
    {
        var score = Song();
        var selection = new Selection();
        selection.SelectBeat(BeatAt(score, 0, 0, 0));
        var chordLow = NoteItem(score, 0, 0, 0, 0);
        var single = NoteItem(score, 0, 0, 1, 0);

        selection.Combine(score, [chordLow, single], SelectionCombine.Add);

        // The whole chord became its two notes; the note found inside it is not there twice.
        Assert.Equal(3, selection.Items.Count);
        Assert.All(selection.Items, item => Assert.False(item.IsWholeBeat));
        Assert.Contains(single, selection.Items);
        Assert.Equal(2, selection.Items.Count(item => item.Position.Beat == 0));
    }

    [Fact]
    public void Combine_SubtractTakesNotesOutOfAChordAndARestOutOfTheSelection()
    {
        var score = Song();
        var selection = BarZeroSelected(score);
        var chordLow = NoteItem(score, 0, 0, 0, 0);

        selection.Combine(score, [chordLow, RestItem(score, 0, 2)], SelectionCombine.Subtract);

        Assert.Equal(3, selection.Items.Count);
        Assert.DoesNotContain(chordLow, selection.Items);
        Assert.DoesNotContain(selection.Items, item => item.Position.Beat == 2);
        Assert.Equal(2, selection.Items.Count(item => item.Position.Beat != 0));

        var result = new TransposeSelectionCommand(selection.Items.ToList(), 1).Apply(score);
        Assert.True(result.Success, result.Message);
    }

    [Fact]
    public void Combine_IntersectKeepsOnlyWhatIsInBoth()
    {
        var score = Song();
        var selection = BarZeroSelected(score);
        var chordLow = NoteItem(score, 0, 0, 0, 0);

        selection.Combine(score, [chordLow, NoteItem(score, 0, 1, 2, 0)], SelectionCombine.Intersect);

        Assert.Equal([chordLow], selection.Items);
    }

    [Theory]
    [InlineData(SelectionCombine.Replace)]
    [InlineData(SelectionCombine.Add)]
    [InlineData(SelectionCombine.Subtract)]
    [InlineData(SelectionCombine.Intersect)]
    public void Combine_NothingFoundLeavesTheSelectionAndSaysSo(SelectionCombine mode)
    {
        var score = Song();
        var selection = BarZeroSelected(score);
        var before = selection.Items.ToList();

        string message = selection.Combine(score, [], mode);

        Assert.Contains("unchanged", message);
        Assert.Equal(before, selection.Items);
    }
}
