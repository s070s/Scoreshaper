using GuitarProWizard.Core.Editing;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Editing;

public class EditTestHelperTests(ITestOutputHelper output)
{
    private const string Song = "\\title \"T\" . :4 0.6 2.6 3.6 0.6 |";

    [Fact]
    public void Helper_FailsWhenTheSavedNoteDiffersFromTheExpectedSong()
    {
        var command = new TestEditCommand(0, 0, 0, beat => beat.Notes[0].Fret = 7, "Set fret 7");

        Assert.ThrowsAny<Exception>(() =>
            EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(Song), command, "\\title \"T\" . :4 8.6 2.6 3.6 0.6 |"));
    }

    [Theory]
    [InlineData("2.6 2.6 3.6 0.6 |", "2.6 -.6 3.6 0.6 |")] // only a tie
    [InlineData("0.6.8 2.6.8 |", "0.6.8{d} 2.6.8 |")] // only a dot
    [InlineData("0.6.8 2.6.8 3.6.8 |", "0.6.8{tu 3} 2.6.8{tu 3} 3.6.8{tu 3} |")] // only a tuplet
    [InlineData("0.6 2.6 r |", "0.6 2.6 r.2 |")] // only the length of a rest
    public void Helper_FailsWhenOnlyTheRhythmOfTheSavedSongDiffers(string savedBars, string expectedBars)
    {
        var score = TestSongs.FromAlphaTex(NoteCommandTests.Song(savedBars));
        var keepAsItIs = new TestEditCommand(0, 0, 0, _ => { }, "Change nothing");

        Assert.Throws<Xunit.Sdk.EqualException>(() => EditTestHelper.AssertSavedAs(score, keepAsItIs, NoteCommandTests.Song(expectedBars)));
    }

    [Fact]
    public void Snapshot_RestoresTheBeatsAgainAfterTheCommandRanAgain()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var command = new TestEditCommand(0, 0, 1, beat => beat.Notes[0].Fret = 9, "Set fret 9");
        var before = EditTestHelper.SavedContent(score);

        for (int round = 0; round < 2; round++)
        {
            Assert.True(command.Apply(score).Success);
            command.Undo(score);
        }

        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    /// <summary>Probe for the speed target (under 1 ms median): one command on a 400-bar song, finish and check included.</summary>
    [Fact]
    public void Probe_OneCommandOnA400BarSong()
    {
        const int Bars = 400;
        const int Runs = 50;
        var score = TestSongs.FromBarFrets(Enumerable.Repeat(5, Bars).ToArray());
        var times = new List<double>();
        for (int run = 0; run < Runs; run++)
        {
            int fret = run % 2 == 0 ? 3 : 5;
            var command = new TestEditCommand(0, Bars / 2, 0, beat => beat.Notes[0].Fret = fret, "Set fret");
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            Assert.True(command.Apply(score).Success);
            times.Add(System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }

        output.WriteLine($"{Bars} bars, {Runs} runs: median {times.Order().ElementAt(Runs / 2):F3} ms, worst {times.Max():F3} ms");
    }
}
