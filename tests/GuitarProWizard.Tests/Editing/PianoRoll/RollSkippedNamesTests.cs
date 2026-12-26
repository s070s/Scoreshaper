using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollWriteBackSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>Move to track, Copy to tracks and Up with Scale lock name the notes they leave out (R3-D03-006).</summary>
public class RollSkippedNamesTests
{
    // A quarter and a triplet in the first track, an empty second track.
    private const string TwoTracks =
        "\\track \"G\" :4 3.5 :8 3.4 {tu 3} 5.4 {tu 3} 7.4 {tu 3} :4 r r | \\track \"H\" :1 r |";

    private const int LastTripletBeat = 3;

    /// <summary>The quarter and two of the three triplet notes: a triplet goes only as a whole group.</summary>
    private static void SelectPartOfTheTriplet(EditorScreen screen) =>
        screen.Selection.Combine(screen.Score, [.. RollKeyEdits.SelectAll(ModelOf(screen)).Where(item => item.Position.Beat < LastTripletBeat)], SelectionCombine.Add);

    private static void SelectAllOfTheBar(EditorScreen screen) =>
        screen.Selection.Combine(screen.Score, RollKeyEdits.SelectAll(ModelOf(screen)), SelectionCombine.Add);

    private static ToolValues MoveValues(bool isCopy) =>
        ToolValues.Defaults(RollTrackTools.MoveFields).With("track", "2").With("tracks", "2").With("copy", isCopy ? "true" : "false");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MoveAndCopy_NameTheTripletTheyLeaveOut(bool isCopy)
    {
        var screen = Screen(TwoTracks);
        SelectPartOfTheTriplet(screen);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = RollTrackTools.MoveToTrack(screen, MoveValues(isCopy));

        Assert.True(result.Success, result.Message);
        Assert.Contains("tuplet", result.Message);
        screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void UpWithScaleLock_NamesTheGraceNote_AndSaysWhereTheNotesAreAndWhichToPlay()
    {
        const string graceNoteThenTriplet = "\\track \"G\" :4 3.5 5.5 {gr} :8 3.4 {tu 3} 5.4 {tu 3} 7.4 {tu 3} :4 r r |";
        var screen = Screen(graceNoteThenTriplet);
        var scale = RollScale.MajorOn(0);
        int expected = scale.Step(48, 1);
        int highest = scale.Step(57, 1);

        var edit = RollKeyEdits.MoveInScale(screen.Score, ModelOf(screen), RollKeyEdits.SelectAll(ModelOf(screen)), 1, scale);

        Assert.Contains("grace", edit.Message);
        Assert.Equal(expected, edit.PitchToHear);
        Assert.Equal(new RollArea(0, 2 * Quarter, expected, highest), edit.Area);
        ApplyAndCheckUndo(screen, edit.Command);
    }

    [Fact]
    public void TheLineUnderTheMoveSettings_CountsOnlyTheNotesThatWillGo()
    {
        var screen = Screen(TwoTracks);
        SelectAllOfTheBar(screen);

        string line = RollTrackTools.PreviewMove(screen, MoveValues(false));

        Assert.StartsWith("4 notes move to track 2", line);
    }

    [Fact]
    public void TheLineUnderTheMoveSettings_LeavesOutAPartOfATriplet()
    {
        var screen = Screen(TwoTracks);
        SelectPartOfTheTriplet(screen);

        string line = RollTrackTools.PreviewMove(screen, MoveValues(false));

        Assert.StartsWith("1 note moves to track 2", line);
    }
}
