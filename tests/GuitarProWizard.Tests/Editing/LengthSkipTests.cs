using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>R7-H10-002: a note that cannot take a new length is left out and named; the other selected notes change.</summary>
public class LengthSkipTests
{
    private const string TupletFix = "Take the tuplet off first to change these lengths (the tuplet button again).";
    private const string Triplet = "0.6.8{tu 3} 2.6.8{tu 3} 3.6.8{tu 3} 0.6.2 0.6.4 |";

    private static List<BeatPosition> At(params int[] beats) => [.. beats.Select(beat => Beat(0, beat))];

    [Fact]
    public void Halve_ChangesTheOtherBarsAndNamesTheTriplet()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6.1 | 0.6.1 | 0.6.8{tu 3} 2.6.8{tu 3} 3.6.8{tu 3} 0.6.4 0.6.2 | 0.6.1 |"));
        List<int> counts = [1, 1, 5, 1];
        var all = counts.SelectMany((count, bar) => Enumerable.Range(0, count).Select(beat => Beat(bar, beat))).ToList();

        EditTestHelper.AssertUndoRestoresBytes(score, new ScaleLengthsCommand(all, false));
        var result = new ScaleLengthsCommand(all, false).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Skipped 3 beats of a tuplet: bar 3 beat 1, bar 3 beat 2, bar 3 beat 3. " + TupletFix, result.Message);
        var bars = score.Tracks[0].Staves[0].Bars;
        Assert.Equal(Duration.Half, bars[0].Voices[0].Beats[0].Duration);
        Assert.Equal(Duration.Eighth, bars[2].Voices[0].Beats[0].Duration);
        Assert.Equal(Duration.Eighth, bars[2].Voices[0].Beats[3].Duration);
    }

    [Fact]
    public void Halve_LeavesASixtyFourthAndNamesIt()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6.8 2.6.64 r.64 r.32 r.16 3.6.4 0.6.2 |"));

        var result = new ScaleLengthsCommand(At(0, 1), false).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Skipped 1 beat already at the shortest or longest length: bar 1 beat 3. A length goes from a 1/1 note to a 1/64 note.", result.Message);
        Assert.Equal(Duration.Sixteenth, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Duration);
    }

    [Fact]
    public void EveryBeatLeftOut_IsRefusedWithTheReport()
    {
        AssertRefused(Song(Triplet), new ScaleLengthsCommand(At(0, 1, 2), false), "Skipped 3 beats of a tuplet: bar 1 beat 1, bar 1 beat 2, bar 1 beat 3. " + TupletFix);
    }

    [Fact]
    public void Lengthen_WithAPush_LeavesTheTripletAndNamesIt()
    {
        const string song = "0.6.4 2.6.4 3.6.8{tu 3} 5.6.8{tu 3} 7.6.8{tu 3} 8.6.4 | r.1 |";
        var result = new ScaleLengthsCommand(At(0, 1, 2, 3, 4, 5), true).Apply(TestSongs.FromAlphaTex(Song(song)));

        Assert.StartsWith("Skipped 3 beats of a tuplet: bar 2 beat 1", result.Message);
        AssertProven(Song(song), () => new ScaleLengthsCommand(At(0, 1, 2, 3, 4, 5), true), "0.6.2 2.6.2 | 3.6.8{tu 3} 5.6.8{tu 3} 7.6.8{tu 3} 8.6.2 r.4 |");
    }

    [Fact]
    public void Lengthen_LeavesAWholeNoteAndPushesTheQuarters()
    {
        List<BeatPosition> all = [Beat(0, 0), Beat(1, 0), Beat(1, 1), Beat(1, 2), Beat(1, 3)];

        AssertProven(Song("0.6.1 | 2.6.4 3.6.4 5.6.4 7.6.4 | r.1 | r.1 |"), () => new ScaleLengthsCommand(all, true), "0.6.1 | 2.6.2 3.6.2 | 5.6.2 7.6.2 | r.1 |");
    }

    [Fact]
    public void Join_InATripletNamesTheBarAndBeat()
    {
        AssertRefused(Song(Triplet), new JoinCommand(At(2, 3)), "Bar 1 beat 3: This beat is part of a tuplet, so its length cannot be changed here.");
    }
}
