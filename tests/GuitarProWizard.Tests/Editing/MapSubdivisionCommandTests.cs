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
    public void Map_UndoAndRedoGiveTheSameFile_AndItSavesAsMidi()
    {
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(FourQuarters), Map("1/16", 0, 0, 1, 2, 3));
        EditTestHelper.AssertRedoRepeatsApply(TestSongs.FromAlphaTex(FourQuarters), Map("1/16", 0, 0, 1, 2, 3));
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(FourQuarters), Map("1/16", 0, 0, 1, 2, 3));
    }
}
