using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A paste that added bars leaves the older bars it covered ready for drawing and playing, after its undo and after a refusal.</summary>
public class ClipboardUndoFinishTests
{
    private const string Plain = "0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | 1.6 1.6 1.6 1.6 | ";

    private static PasteCommand ThreeBarsOntoTheSecondLast(Score score)
    {
        var selection = new Selection();
        selection.SelectBars(score, 0, 0, 0, 2);
        var copied = ClipboardContent.Copy(score, selection.Items, out string problem);
        Assert.Equal("", problem);
        return new PasteCommand(copied!, new BeatPosition(0, 0, 4, 0, 0));
    }

    // Drawing reads the group of a tuplet beat and the first note of a tied one; both must be there.
    private static void AssertDrawsAndPlays(Score score)
    {
        var beats = ScoreFacts.AllBeats(score).ToList();
        Assert.All(beats.Where(beat => beat.HasTuplet), beat => Assert.NotNull(beat.TupletGroup));
        Assert.All(beats.SelectMany(beat => beat.Notes).Where(note => note.IsTieDestination), note => Assert.NotNull(note.TieOrigin));
        Assert.NotEmpty(MidiWriter.ToBytes(score));
    }

    [Fact]
    public void Undo_OfAPastePastTheEndOverATriplet_LeavesTheTripletReady()
    {
        var score = TestSongs.FromAlphaTex(Song(Plain + "5.5.8{tu 3} 6.5.8{tu 3} 7.5.8{tu 3} r.4 r r | 9.6.4 9.6 9.6 9.6 |"));
        var paste = ThreeBarsOntoTheSecondLast(score);
        Assert.True(paste.Apply(score).Success);

        paste.Undo(score);

        Assert.Equal(6, score.MasterBars.Count);
        AssertDrawsAndPlays(score);
    }

    [Fact]
    public void RefusedPastePastTheEnd_OverATiedNote_LeavesTheTieReady()
    {
        // The second bar pasted over is shorter than the copied one, so the paste is refused after the tie of the first was taken off.
        var score = TestSongs.FromAlphaTex(Song(Plain + "5.5.4 -.5 r r | \\ts 3 4 9.6.4 9.6 9.6 |"));
        var before = EditTestHelper.SavedContent(score);

        var result = ThreeBarsOntoTheSecondLast(score).Apply(score);

        Assert.False(result.Success);
        Assert.Equal(6, score.MasterBars.Count);
        AssertDrawsAndPlays(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }
}
