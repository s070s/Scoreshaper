using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class SplitNotesCommandTests
{
    private const int Eighth = 480;
    private const int Quarter = 960;
    private const int Half = 1920;

    private static SplitNotesCommand Split(SplitPlace place, int stepTicks, double cursorTick, params int[] beats) =>
        new([.. beats.Select(beat => new SelectedItem(Beat(0, beat), null))], place, stepTicks, cursorTick);

    [Fact]
    public void AtTheCursor_TheNoteIsCutThereIntoTwoNotesThatTogetherLastAsLongAsBefore()
    {
        AssertProven(Song("1.6.1 |"), () => Split(SplitPlace.Cursor, 0, Half, 0), "1.6.2 1.6.2 |");
        AssertProven(Song("1.6.2 2.6.2 |"), () => Split(SplitPlace.Cursor, 0, Quarter, 0), "1.6.4 1.6.4 2.6.2 |");
    }

    [Fact]
    public void AtEveryBeat_ALongNoteBecomesOneNotePerBeat_AndANoteInsideOneBeatIsLeft()
    {
        AssertProven(Song("1.6.1 |"), () => Split(SplitPlace.Beats, 0, 0, 0), "1.6.4 1.6.4 1.6.4 1.6.4 |");
        AssertProven(Song("1.6.8 2.6.8 3.6.4 4.6.2 |"), () => Split(SplitPlace.Beats, 0, 0, 0, 1, 2, 3), "1.6.8 2.6.8 3.6.4 4.6.4 4.6.4 |");
    }

    [Fact]
    public void AtEverySubdivision_TheGridCountsFromTheBarStart_AlsoForANoteThatStartsOffTheGrid()
    {
        AssertProven(Song("1.6.2 r.2 |"), () => Split(SplitPlace.Subdivision, Eighth, 0, 0), "1.6.8 1.6.8 1.6.8 1.6.8 r.2 |");
        AssertProven(Song("r.8 2.6.2 r.4 r.8 |"), () => Split(SplitPlace.Subdivision, Quarter, 0, 1), "r.8 2.6.8 2.6.4 2.6.8 r.4 r.8 |");
    }

    [Fact]
    public void AChordIsCutWholeAndEveryPieceKeepsAllItsNotes()
    {
        var score = TestSongs.FromAlphaTex(Song("(0.6 2.5).2 r.2 |"));

        Assert.True(Split(SplitPlace.Beats, 0, 0, 0).Apply(score).Success);

        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal([4, 4, 2], beats.Select(beat => (int)beat.Duration));
        Assert.Equal([2, 2, 0], beats.Select(beat => beat.Notes.Count));
        Assert.All(beats.Take(2).SelectMany(beat => beat.Notes), note => Assert.False(note.IsTieDestination));
        Assert.Equal((double)(Half + Half), score.Tracks[0].Staves[0].Bars[0].Voices[0].CalculateDuration());
    }

    [Fact]
    public void ANoteThatDoesNotCrossAPointIsLeft_AndASelectionWithNoneIsRefused()
    {
        AssertRefused(Song("1.6 2.6 3.6 4.6 |"), Split(SplitPlace.Beats, 0, 0, 0, 1), "No selected note lasts over a split point, so nothing was changed.");
        AssertRefused(Song("1.6.1 |"), Split(SplitPlace.Cursor, 0, 0, 0),
            "The cursor stands at the edge of the selected notes. Put it on a note of another voice, or choose At every beat.");
        AssertRefused(Song("1.6.1 |"), Split(SplitPlace.Subdivision, 0, 0, 0), "Pick a subdivision to split at.");
        AssertRefused(Song("1.6.1 |"), Split(SplitPlace.Beats, 0, 0), "Nothing is selected.");
    }

    [Fact]
    public void APieceThatCannotBeWrittenSkipsTheBeatAndNamesIt()
    {
        AssertRefused(Song("1.6.1 |"), Split(SplitPlace.Cursor, 0, 2000, 0),
            "Skipped 1 beat whose length does not divide that way: bar 1, beat 1. Choose another grid or number of pieces, or a note whose length divides by it.");
    }

    [Fact]
    public void TheCutNoteLosesItsMidiSoundLength_AndKeepsItsVelocity_AndUndoRestoresIt()
    {
        var score = TestSongs.FromAlphaTex(Song("1.6.1 |"));
        var note = ScoreFacts.AllNotes(score).First();
        NotePerformances.Set(note, new NotePerformance(Velocity: 90, LengthTicks: 5000));
        var before = EditTestHelper.SavedContent(score);
        var command = Split(SplitPlace.Beats, 0, 0, 0);

        Assert.True(command.Apply(score).Success);

        var pieces = ScoreFacts.AllNotes(score).Select(piece => NotePerformances.Get(piece)).ToList();
        Assert.Equal(4, pieces.Count);
        Assert.All(pieces, values => Assert.Equal((90, (int?)null), (values!.Velocity, values.LengthTicks)));

        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal(5000, NotePerformances.Get(ScoreFacts.AllNotes(score).Single())!.LengthTicks);
    }

    [Fact]
    public void Tied_ThePiecesAfterTheFirstAreTiedToThePieceBefore_PitchAndTotalLengthStay()
    {
        AssertProven(Song("1.6.1 |"), () => new SplitNotesCommand([new SelectedItem(Beat(0, 0), null)], SplitPlace.Beats, 0, 0, true), "1.6.4 -.6.4 -.6.4 -.6.4 |");
        AssertProven(Song("1.6.2 r.2 |"), () => new SplitNotesCommand([new SelectedItem(Beat(0, 0), null)], SplitPlace.Cursor, 0, Quarter, true), "1.6.4 -.6.4 r.2 |");
    }

    [Fact]
    public void Tied_AChordKeepsEveryNoteTiedOnEveryPieceAfterTheFirst_AndUndoRestoresTheSong()
    {
        var score = TestSongs.FromAlphaTex(Song("(0.6 2.5).2 r.2 |"));
        var command = new SplitNotesCommand([new SelectedItem(Beat(0, 0), null)], SplitPlace.Beats, 0, 0, true);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(command.Apply(score).Success);

        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal([false, false], beats[0].Notes.Select(note => note.IsTieDestination));
        Assert.Equal([true, true], beats[1].Notes.Select(note => note.IsTieDestination));
        Assert.Equal(beats[0].Notes.Select(note => note.RealValue), beats[1].Notes.Select(note => note.RealValue));

        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData("tu (7 4)", 7, "8")]
    [InlineData("tu (9 8)", 9, "16")]
    public void AtEveryBeat_AHalfNoteBehindALongGroup_IsSplitAsWithoutTheGroup(string tuplet, int notes, string length)
    {
        string group = string.Join(" ", Enumerable.Repeat($"3.6.{length}{{{tuplet}}}", notes));
        var score = TestSongs.FromAlphaTex(Song(group + " 1.6.2 |"));

        var result = Split(SplitPlace.Beats, 0, 0, notes).Apply(score);

        Assert.True(result.Success, result.Message);
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(notes + 2, beats.Count);
        Assert.Equal([Duration.Quarter, Duration.Quarter], beats.Skip(notes).Select(beat => beat.Duration));
    }
}
