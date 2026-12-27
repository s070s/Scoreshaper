using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Join bars, Split bar, a time signature and a pickup bar take the marks that tie a recording to the score along with their music.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class SyncPointBarToolTests
{
    private const string FullBar = "3.6 5.6 7.6 8.6";

    private static Score Song(string firstBar = FullBar)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"S\" . :4 {firstBar} | {FullBar} | {FullBar} |");
        Mark(score, 0, 0, 1000);
        Mark(score, 0, 0.5, 2000);
        Mark(score, 1, 0, 3000);
        Mark(score, 1, 0.5, 4000);
        return score;
    }

    private static void Mark(Score score, int bar, double ratio, int milliseconds)
    {
        var value = new SyncPointData { BarOccurence = 0, MillisecondOffset = milliseconds };
        score.MasterBars[bar].AddSyncPoint(new Automation { Type = AutomationType.SyncPoint, RatioPosition = ratio, SyncPointValue = value });
    }

    /// <summary>Each mark as "bar:ticks into the bar:milliseconds of the recording".</summary>
    private static List<string> Marks(Score score) =>
        [.. score.MasterBars.SelectMany(bar => (bar.SyncPoints ?? []).Select(mark => string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{bar.Index + 1}:{Math.Round(mark.RatioPosition * bar.CalculateDuration())}:{mark.SyncPointValue!.MillisecondOffset}")))];

    private static List<string> Places(IEnumerable<string> marks) => [.. marks.Select(mark => mark[..mark.LastIndexOf(':')])];

    /// <summary>The command puts the marks at these places, a saved file keeps them there, and Undo gives the same song.</summary>
    private static void AssertMoved(Score score, IEditCommand command, params string[] expected)
    {
        var before = EditTestHelper.SavedContent(score);
        var marksBefore = Marks(score);
        var history = new EditHistory(score);

        var result = history.Do(command);

        Assert.True(result.Success, result.Message);
        Assert.Equal(expected, Marks(score));
        // A file without a recording counts its times from the first mark, so only the places are compared.
        Assert.Equal(Places(expected), Places(Marks(ScoreReader.Load(GuitarProWriter.ToBytes(score)))));
        Assert.True(history.Undo().Success);
        Assert.Equal(marksBefore, Marks(score));
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void JoinBars_KeepsEveryMarkAtItsNote() =>
        AssertMoved(Song(), new JoinBarsCommand(0, 1), "1:0:1000", "1:1920:2000", "1:3840:3000", "1:5760:4000");

    [Fact]
    public void SplitBar_GivesTheLaterMarksToTheSecondBar() =>
        AssertMoved(Song(), new SplitBarCommand(new BeatPosition(0, 0, 0, 0, 2)), "1:0:1000", "2:0:2000", "3:0:3000", "3:1920:4000");

    [Fact]
    public void ANewTimeSignature_PutsTheMarksWithTheirMusic() =>
        AssertMoved(Song(), new TimeSignatureCommand(0, 3, 4), "1:0:1000", "1:1920:2000", "2:960:3000", "3:0:4000");

    [Fact]
    public void APickup_ThatCutsTheEndOfTheBar_DropsTheMarkThere() =>
        AssertMoved(Song(), new PickupBarCommand(8), "1:0:1000", "2:0:3000", "2:1920:4000");

    [Fact]
    public void APickup_ThatTakesRestsOffTheFront_MovesTheMarks_AndBackAgain()
    {
        AssertMoved(Song("r r 7.6 8.6"), new PickupBarCommand(8), "1:0:2000", "2:0:3000", "2:1920:4000");

        var score = Song("r r 7.6 8.6");
        var history = new EditHistory(score);
        Assert.True(history.Do(new PickupBarCommand(8)).Success);
        Assert.True(history.Do(new PickupBarCommand(0)).Success);
        Assert.Equal(["1:1920:2000", "2:0:3000", "2:1920:4000"], Marks(score));
    }

    [Fact]
    public void APickup_ThatCutsTheOnlyMark_LeavesNone()
    {
        var score = TestSongs.FromAlphaTex($"\\title \"S\" . :4 {FullBar} | {FullBar} |");
        Mark(score, 0, 0.75, 1000);

        AssertMoved(score, new PickupBarCommand(8));
    }
}
