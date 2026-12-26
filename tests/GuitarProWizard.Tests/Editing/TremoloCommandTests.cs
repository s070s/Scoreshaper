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
    public void Run_SetsTheSameTremoloMark_OnAQuarterAndAHalfNote(Duration speed, int marks)
    {
        var score = TestSongs.FromAlphaTex(Song(Notes));

        var result = Tremolo(speed, 0, 1).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(marks, BeatOf(score, 0).TremoloPicking!.Marks);
        Assert.Equal(marks, BeatOf(score, 1).TremoloPicking!.Marks);
        Assert.True(string.IsNullOrEmpty(result.Message), result.Message);
    }

    [Fact]
    public void Run_SkipsABeatAsShortAsTheSpeed_AndNamesIt_WritingTheOthers()
    {
        var score = TestSongs.FromAlphaTex(Song(Notes));

        var result = Tremolo(Duration.Eighth, 0, 2).Apply(score);

        Assert.True(result.Success);
        Assert.Equal("Skipped 1 beat whose length does not fit this speed: bar 1, beat 4. Choose a faster speed: the note must last longer than one stroke.", result.Message);
        Assert.True(BeatOf(score, 0).IsTremolo);
        Assert.False(BeatOf(score, 2).IsTremolo);
        AssertRefused(Song(Notes), Tremolo(Duration.Eighth, 2), "Skipped 1 beat whose length does not fit this speed: bar 1, beat 4. Choose a faster speed: the note must last longer than one stroke.");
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
        Assert.Equal(2, BeatOf(reopened, 1).TremoloPicking!.Marks);
        Assert.False(Tremolo(Duration.Sixteenth, 0, 1).Apply(score).Success);
    }
}
