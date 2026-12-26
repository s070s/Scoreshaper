using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class ArpeggioTests
{
    // A quarter-note chord of E2 (40), B2 (47) and E3 (52), then three single notes, in a full 4/4 bar.
    private const string Chord = "(0.6 2.5 2.4).4 3.6 5.6 7.6 |";
    private static readonly IReadOnlyList<int> NoCustom = [];
    private static readonly int[] ChordPitches = [40, 47, 52];
    private static readonly int[] ThreeBeats = [0, 1, 2];

    private static List<SelectedItem> OnTheChord() => [new SelectedItem(Beat(0, 0), null)];

    private static ArpeggioCommand Arpeggio(ArpeggioPattern pattern, ArpeggioSubdivision subdivision, IReadOnlyList<int>? custom = null, int seed = 1) =>
        new(OnTheChord(), pattern, subdivision, custom ?? NoCustom, seed);

    private static (Score Score, EditResult Result) Run(ArpeggioCommand command, string bars = Chord)
    {
        var score = TestSongs.FromAlphaTex(Song(bars));
        return (score, command.Apply(score));
    }

    private static List<Beat> BarBeats(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.ToList();

    private static List<int> Pitches(Score score, int count) => [.. BarBeats(score).Take(count).Select(beat => (int)beat.Notes[0].RealValue)];

    [Theory]
    [InlineData(ArpeggioPattern.Up, "0.6.8 2.5.8 2.4.8 0.6.8")]
    [InlineData(ArpeggioPattern.Down, "2.4.8 2.5.8 0.6.8 2.4.8")]
    [InlineData(ArpeggioPattern.UpDown, "0.6.8 2.5.8 2.4.8 2.5.8")]
    [InlineData(ArpeggioPattern.DownUp, "2.4.8 2.5.8 0.6.8 2.5.8")]
    public void Pattern_WritesTheChordNotesInItsOrder_FillingTheBeat_PitchAndRhythmNoteByNote(ArpeggioPattern pattern, string expectedNotes)
    {
        // A half-note chord with eighth notes is four notes; the beats after it stay where they were.
        const string halfChord = "(0.6 2.5 2.4).2 3.6.4 5.6.4 |";
        AssertProven(Song(halfChord), () => Arpeggio(pattern, ArpeggioSubdivision.Eighth), expectedNotes + " 3.6.4 5.6.4 |");
    }

    [Fact]
    public void Pattern_UndoAndRedoGiveTheSameSongAndNextNoteId()
    {
        EditTestHelper.AssertRedoRepeatsApply(TestSongs.FromAlphaTex(Song(Chord)), Arpeggio(ArpeggioPattern.UpDown, ArpeggioSubdivision.Eighth));
    }

    [Fact]
    public void Custom_RepeatsTheNoteNumbers_AndCountsRoundWhenTheChordIsShorter()
    {
        var (score, result) = Run(Arpeggio(ArpeggioPattern.Custom, ArpeggioSubdivision.Sixteenth, ArpeggioCommand.ParseCustom("1 3-2,5")));

        Assert.True(result.Success, result.Message);
        // Four sixteenths: low, high, middle, then 5 counts round (5 - 1) % 3 = 1, the middle note again.
        Assert.Equal([40, 52, 47, 47], Pitches(score, 4));
        Assert.Empty(ArpeggioCommand.ParseCustom("1 x"));
        Assert.Empty(ArpeggioCommand.ParseCustom("13"));
    }

    [Theory]
    [InlineData(ArpeggioSubdivision.Eighth, 2, 480)]
    [InlineData(ArpeggioSubdivision.Sixteenth, 4, 240)]
    [InlineData(ArpeggioSubdivision.ThirtySecond, 8, 120)]
    [InlineData(ArpeggioSubdivision.EighthTriplet, 3, 320)]
    [InlineData(ArpeggioSubdivision.SixteenthTriplet, 6, 160)]
    public void EverySubdivision_FillsExactlyTheLengthOfTheChord(ArpeggioSubdivision subdivision, int notes, int ticks)
    {
        var (score, result) = Run(Arpeggio(ArpeggioPattern.Up, subdivision));

        Assert.True(result.Success, result.Message);
        var beats = BarBeats(score);
        Assert.Equal(notes + 3, beats.Count);
        Assert.All(beats.Take(notes), beat => Assert.Equal(ticks, (int)Math.Round(beat.DisplayDuration)));
        Assert.Equal(960, beats.Take(notes).Sum(beat => (int)Math.Round(beat.DisplayDuration)));
        Assert.Equal(3840, beats.Sum(beat => (int)Math.Round(beat.DisplayDuration)));
        Assert.Equal(960, (int)beats[notes].PlaybackStart);
    }

    [Fact]
    public void Random_IsRepeatableFromItsSeed_AndNeverPlaysTheSameNoteTwiceInARow()
    {
        var (first, _) = Run(Arpeggio(ArpeggioPattern.Random, ArpeggioSubdivision.ThirtySecond, seed: 42));
        var (again, _) = Run(Arpeggio(ArpeggioPattern.Random, ArpeggioSubdivision.ThirtySecond, seed: 42));
        var (other, _) = Run(Arpeggio(ArpeggioPattern.Random, ArpeggioSubdivision.ThirtySecond, seed: 43));

        var order = Pitches(first, 8);
        Assert.Equal(order, Pitches(again, 8));
        Assert.NotEqual(order, Pitches(other, 8));
        Assert.All(order.Zip(order.Skip(1)), pair => Assert.NotEqual(pair.First, pair.Second));
        Assert.All(order, pitch => Assert.Contains(pitch, ChordPitches));
    }

    [Fact]
    public void BeatsThatAreNotChordsOrDoNotFit_AreLeftOrSkippedAndNamed_OthersChange()
    {
        // Beat 1: chord that fits; beat 2: one note (left); beat 3: a chord of 480 ticks that eighth triplets do not divide (skipped).
        const string bars = "(0.6 2.5).4 3.6.4 (0.6 2.5).8 r.8 5.6.4 |";
        var score = TestSongs.FromAlphaTex(Song(bars));
        var items = ThreeBeats.Select(beat => new SelectedItem(Beat(0, beat), null)).ToList();

        var result = new ArpeggioCommand(items, ArpeggioPattern.Up, ArpeggioSubdivision.EighthTriplet, NoCustom, 1).Apply(score);

        Assert.True(result.Success);
        Assert.Contains("Skipped 1 beat", result.Message, StringComparison.Ordinal);
        Assert.Contains("bar 1, beat 3", result.Message, StringComparison.Ordinal);
        Assert.Contains("Left 1 beat that is not a chord", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NothingChanges_WhenNoChordCanTakeTheArpeggio()
    {
        AssertRefused(Song("0.6 2.6 3.6 0.6 |"), Arpeggio(ArpeggioPattern.Up, ArpeggioSubdivision.Eighth), "Left 1 beat that is not a chord.");
        AssertRefused(Song(Chord), Arpeggio(ArpeggioPattern.Custom, ArpeggioSubdivision.Eighth), "Type the note numbers of the custom pattern, such as 1 3 2 4.");
    }

    [Fact]
    public void Undo_RestoresTheSongExactly_AndRedoGivesTheArpeggioAgain()
    {
        var score = TestSongs.FromAlphaTex(Song(Chord));
        var history = new EditHistory(score);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(history.Do(Arpeggio(ArpeggioPattern.UpDown, ArpeggioSubdivision.Sixteenth)).Success);
        var after = EditTestHelper.SavedContent(score);
        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(history.Redo().Success);
        Assert.Equal(after, EditTestHelper.SavedContent(score));
    }
}
