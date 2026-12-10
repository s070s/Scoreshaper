using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class MapSubdivisionCommandTests
{
    private const string Header = "\\title \"T\" . ";
    private const string FourQuarters = Header + ":4 1.6 2.6 3.6 4.6 |";

    private static MapSubdivisionCommand Map(string grid, int bar, params int[] beats) => new([.. beats.Select(beat => Beat(bar, beat))], grid);

    [Fact]
    public void FourQuartersToSixteenths_PutEachPitchOnItsFirstSixteenth_ThenThreeSixteenthRests()
    {
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(FourQuarters), Map("1/16", 0, 0, 1, 2, 3), Header + ":16 1.6 r r r 2.6 r r r 3.6 r r r 4.6 r r r |");
    }

    [Fact]
    public void OnlyTheSelectedNotesMap_AndTheOthersAndTheBarLengthStay()
    {
        var score = TestSongs.FromAlphaTex(FourQuarters);

        Assert.True(Map("1/8", 0, 1, 2).Apply(score).Success);

        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(["1/4", "2/8", "r/8", "3/8", "r/8", "4/4"], beats.Select(beat => $"{(beat.Notes.Count == 0 ? "r" : (int)beat.Notes[0].Fret)}/{(int)beat.Duration}"));
        Assert.Empty(BarRules.FindLengthProblems(score));
    }

    [Fact]
    public void AChordMapsAsAUnit_AllPitchesOnTheFirstStep()
    {
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(Song("(0.6 2.5 2.4).4 3.6.4 r.2 |")), Map("1/8", 0, 0), Header + ":8 (0.6 2.5 2.4) r :4 3.6 r.2 |");
    }

    [Theory]
    [InlineData("1/4", 4, false)]
    [InlineData("1/8", 8, false)]
    [InlineData("1/16", 16, false)]
    [InlineData("1/32", 32, false)]
    [InlineData("1/64", 64, false)]
    [InlineData("1/4 triplet", 6, true)]
    [InlineData("1/8 triplet", 12, true)]
    [InlineData("1/16 triplet", 24, true)]
    [InlineData("1/32 triplet", 48, true)]
    [InlineData("1/64 triplet", 96, true)]
    public void EveryTarget_FromQuarterToSixtyFourthAndTheirTriplets_FillsTheWholeNoteWithTheNoteThenRests(string grid, int steps, bool isTriplet)
    {
        var score = TestSongs.FromAlphaTex(Header + ":1 1.6 |");

        Assert.True(Map(grid, 0, 0).Apply(score).Success);

        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(steps, beats.Count);
        Assert.Equal(1d, beats[0].Notes[0].Fret);
        Assert.All(beats.Skip(1), beat => Assert.Empty(beat.Notes));
        Assert.All(beats, beat => Assert.Equal(beats[0].Duration, beat.Duration));
        Assert.All(beats, beat => Assert.Equal(isTriplet ? 3 : 1, (int)beat.TupletNumerator));
        Assert.Equal(3840, (int)Math.Round(beats.Sum(beat => beat.DisplayDuration)));
        Assert.Empty(BarRules.FindLengthProblems(score));
    }

    [Fact]
    public void ATripletTarget_SavesAndReopensAsTriplets_AndSavesAsMidi()
    {
        string song = Song("1.6 2.6 3.6 4.6 |");
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), Map("1/8 triplet", 0, 0), Header + ":8 1.6 {tu 3} r {tu 3} r {tu 3} :4 2.6 3.6 4.6 |");
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(song), Map("1/8 triplet", 0, 0));
        EditTestHelper.AssertRedoRepeatsApply(TestSongs.FromAlphaTex(song), Map("1/8 triplet", 0, 0));
    }

    [Fact]
    public void ATargetLongerThanTheBeatOrNotFittingIt_IsLeftAndListed_TheRestMap()
    {
        var score = TestSongs.FromAlphaTex(Header + ":8 1.6 2.6 :2 3.6 :4 r |");

        var result = Map("1/4", 0, 0, 1, 2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Skipped 2 beats whose length does not divide that way: bar 1 beat 1, bar 1 beat 2. Choose another grid or number of pieces, or a note whose length divides by it.", result.Message);
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal([8, 8, 4, 4, 4], beats.Select(beat => (int)beat.Duration));
        AssertRefused(Header + ":4 1.6 2.6 3.6 4.6 |", Map("1/4 triplet", 0, 0), "Skipped 1 beat whose length does not divide that way: bar 1 beat 1. Choose another grid or number of pieces, or a note whose length divides by it.");
    }

    [Fact]
    public void Map_RefusesASelectionOfRestsOnly()
    {
        AssertRefused(Header + ":4 1.6 2.6 r.2 |", Map("1/8", 0, 2), "Select notes to map first.");
    }

    [Fact]
    public void Map_UndoAndRedoGiveTheSameFile_AndItSavesAsMidi()
    {
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(FourQuarters), Map("1/16", 0, 0, 1, 2, 3));
        EditTestHelper.AssertRedoRepeatsApply(TestSongs.FromAlphaTex(FourQuarters), Map("1/16", 0, 0, 1, 2, 3));
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(FourQuarters), Map("1/16", 0, 0, 1, 2, 3));
    }
}
