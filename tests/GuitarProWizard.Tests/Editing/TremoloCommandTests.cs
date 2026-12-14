using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class TremoloCommandTests
{
    // A quarter note, a half note and two eighth notes.
    private const string Notes = "5.6 5.6.2 5.6.8 5.6.8 |";

    internal static TremoloCommand Tremolo(Duration speed, params int[] beats) =>
        new([.. (beats.Length == 0 ? [0] : beats).Select(beat => new SelectedItem(Beat(0, beat), null))], speed);

    private static Beat BeatOf(Score score, int beat) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat];

    [Theory]
    [InlineData(Duration.Eighth, 1)]
    [InlineData(Duration.Sixteenth, 2)]
    [InlineData(Duration.ThirtySecond, 3)]
    public void Run_SetsTheTremoloMark_ThatRepeatsTheNoteAtTheSpeed_OnAQuarterAndAHalfNote(Duration speed, int quarterStrokes)
    {
        var score = TestSongs.FromAlphaTex(Song(Notes));

        var result = Tremolo(speed, 0, 1).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(quarterStrokes, BeatOf(score, 0).TremoloPicking!.Marks);
        Assert.Equal(speed, BeatOf(score, 0).TremoloSpeed);

        // A half note needs one stroke more; at thirty-second notes that is 4, more than a Guitar Pro file keeps, so that beat is skipped.
        bool halfTakesIt = speed != Duration.ThirtySecond;
        Assert.Equal(halfTakesIt ? speed : null, BeatOf(score, 1).TremoloSpeed);
        Assert.Equal(halfTakesIt, string.IsNullOrEmpty(result.Message));
    }

    [Fact]
    public void Run_AWholeNoteAtSixteenthsIsSkipped_AndTheMessageSaysWholeNotesTakeEighthsAtMost()
    {
        var score = TestSongs.FromAlphaTex(Song("5.6.1 |"));

        var result = Tremolo(Duration.Sixteenth, 0).Apply(score);

        Assert.False(BeatOf(score, 0).IsTremolo);
        Assert.Contains("a whole note takes eighth notes at most; split it first", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Run_SkipsABeatAsShortAsTheSpeed_AndNamesIt_WritingTheOthers()
    {
        var score = TestSongs.FromAlphaTex(Song(Notes));

        var result = Tremolo(Duration.Eighth, 0, 2).Apply(score);

        Assert.True(result.Success);
        Assert.Equal("Skipped 1 beat whose length does not fit this speed: bar 1 beat 3. Choose a faster or slower speed: a note must last 2, 4 or 8 strokes (a whole note takes eighth notes at most; split it first).", result.Message);
        Assert.True(BeatOf(score, 0).IsTremolo);
        Assert.False(BeatOf(score, 2).IsTremolo);
        AssertRefused(Song(Notes), Tremolo(Duration.Eighth, 2), "Skipped 1 beat whose length does not fit this speed: bar 1 beat 3. Choose a faster or slower speed: a note must last 2, 4 or 8 strokes (a whole note takes eighth notes at most; split it first).");
    }

    [Fact]
    public void Run_SavesInGuitarProWithTheMarkAndTheMidiFile_UndoRestoresTheFile_AndAgainIsNothingToDo()
    {
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(Song(Notes)), Tremolo(Duration.Sixteenth));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Song(Notes)), Tremolo(Duration.Sixteenth));

        var score = TestSongs.FromAlphaTex(Song(Notes));
        Assert.True(Tremolo(Duration.Sixteenth, 0, 1).Apply(score).Success);
        var reopened = TestSongs.RoundTrip(score);

        Assert.Equal(2, BeatOf(reopened, 0).TremoloPicking!.Marks);
        Assert.Equal(Duration.Sixteenth, BeatOf(reopened, 0).TremoloSpeed);
        Assert.Equal(Duration.Sixteenth, BeatOf(reopened, 1).TremoloSpeed);
        Assert.False(Tremolo(Duration.Sixteenth, 0, 1).Apply(score).Success);
    }
}
