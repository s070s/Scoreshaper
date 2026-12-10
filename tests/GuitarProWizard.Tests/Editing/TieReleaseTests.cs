using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Tests.Editing;

public class TieReleaseTests
{
    private static Beat BeatAt(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static void Finish(Score score) => BarRules.Finish(score.Tracks[0].Staves[0].Bars);

    [Fact]
    public void Release_MiddleOfAChain_UntiesBothSides_AndKeepsThePitch()
    {
        var score = TestSongs.FromAlphaTex(NoteCommandTests.Song("1.6 -.6 -.6 4.6 |"));
        var middle = BeatAt(score, 0, 1);

        Assert.Equal([BeatAt(score, 0, 0), BeatAt(score, 0, 2)], TieRelease.Partners([middle]));
        TieRelease.Release(middle);
        Finish(score);

        Assert.False(TieRelease.IsTied(BeatAt(score, 0, 0)));
        Assert.False(TieRelease.IsTied(middle));
        Assert.False(TieRelease.IsTied(BeatAt(score, 0, 2)));
        Assert.Equal(EditTestHelper.SavedContent(TestSongs.FromAlphaTex(NoteCommandTests.Song("1.6 1.6 1.6 4.6 |"))), EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Release_OneNoteOfAChord_LeavesTheOtherTieInPlace()
    {
        var score = TestSongs.FromAlphaTex(NoteCommandTests.Song("(1.6 3.5) (-.6 -.5) 3.6 4.6 |"));
        var tied = BeatAt(score, 0, 1);

        TieRelease.Release(tied.GetNoteOnString(NoteCommandTests.LowestString)!);
        Finish(score);

        Assert.False(tied.GetNoteOnString(NoteCommandTests.LowestString)!.IsTieDestination);
        Assert.True(tied.GetNoteOnString(NoteCommandTests.SecondLowestString)!.IsTieDestination);
        Assert.Null(BeatAt(score, 0, 0).GetNoteOnString(NoteCommandTests.LowestString)!.TieDestination);
    }

    [Fact]
    public void Partners_AcrossABarLine_AreFound_AndAnUntiedBeatHasNone()
    {
        var score = TestSongs.FromAlphaTex(NoteCommandTests.Song("1.6.1 | -.6.2 3.6.2 |"));

        Assert.Equal([BeatAt(score, 1, 0)], TieRelease.Partners([BeatAt(score, 0, 0)]));
        Assert.Empty(TieRelease.Partners([BeatAt(score, 0, 0), BeatAt(score, 1, 0)]));
        Assert.Empty(TieRelease.Partners([BeatAt(score, 1, 1)]));

        TieRelease.Release(BeatAt(score, 0, 0));
        Finish(score);

        Assert.False(TieRelease.IsTied(BeatAt(score, 1, 0)));
        Assert.Equal(1, BeatAt(score, 1, 0).Notes[0].Fret);
    }
}
