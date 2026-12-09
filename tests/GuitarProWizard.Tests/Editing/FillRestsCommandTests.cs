using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class FillRestsCommandTests
{
    private static FillRestsCommand Fill(int track, params int[] bars) => new([.. bars.Select(bar => new SelectedItem(new BeatPosition(track, 0, bar, 0, 0), null))]);

    [Fact]
    public void TheEmptyEndIsFilledWithRestsThatEndOnBeats_AHalfRestStartsOnlyOnBeatOneOrThree()
    {
        AssertProven(Song("1.6 |"), () => Fill(0, 0), "1.6.4 r.4 r.2 |");
        AssertProven(Song("1.6.8 |"), () => Fill(0, 0), "1.6.8 r.8 r.4 r.2 |");
        AssertProven(Song("1.6.2 |"), () => Fill(0, 0), "1.6.2 r.2 |");
    }

    [Fact]
    public void ThreeFourBarsAreGroupedBySingleBeats_AndSixEightBarsByDottedQuarters()
    {
        AssertProven("\\title \"T\" . \\ts 3 4 \\track \"A\" :4 1.6 |", () => Fill(0, 0), "1.6.4 r.4 r.4 |");

        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\ts 6 8 \\track \"A\" :8 1.6 |");
        Assert.True(Fill(0, 0).Apply(score).Success);

        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal([(Duration.Eighth, 0), (Duration.Quarter, 0), (Duration.Quarter, 1)], beats.Select(beat => (beat.Duration, (int)beat.Dots)));
        Assert.Empty(BarRules.FindLengthProblems(score));
    }

    [Fact]
    public void SeveralBarsAndTracksAreFilled_BarsNotSelectedAreLeft_AndUndoRestoresTheSong()
    {
        const string song = "\\title \"T\" . \\track \"A\" :4 1.6 | 2.6 2.6 | 3.6 | \\track \"B\" :4 4.6 4.6 4.6 | 5.6 | 6.6 |";
        var score = TestSongs.FromAlphaTex(song);
        var command = new FillRestsCommand([.. Enumerable.Range(0, 2).SelectMany(track => Enumerable.Range(0, 2).Select(bar => new SelectedItem(new BeatPosition(track, 0, bar, 0, 0), null)))]);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(command.Apply(score).Success);

        var problems = BarRules.FindLengthProblems(score);
        Assert.Equal([(0, 2), (1, 2)], problems.Select(problem => (problem.TrackIndex, problem.BarIndex)).Order());
        Assert.All(score.Tracks, track => Assert.Equal(3840.0, track.Staves[0].Bars[0].Voices[0].CalculateDuration()));

        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ABarThatIsFullOrTooLong_IsLeft_AndASelectionWithNoRoomIsRefused()
    {
        AssertRefused(Song("1.6 2.6 3.6 4.6 |"), Fill(0, 0), "No selected bar has room for more rests.");
        AssertRefused(Song("1.6 |"), new FillRestsCommand([]), "Select notes or rests first.");
        AssertRefused(Song("1.6 | 1.6 2.6 3.6 4.6 |"), Fill(0, 1), "No selected bar has room for more rests.");
    }
}
