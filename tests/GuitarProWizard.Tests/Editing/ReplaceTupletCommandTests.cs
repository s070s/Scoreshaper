using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A tuplet becomes another kind in one step, also in a full bar.</summary>
public class ReplaceTupletCommandTests
{
    private const string NoRoom = "Bar 1 has no room for this change: select all notes of the tuplet, or put a rest behind them.";

    private const string Header = "\\title \"T\" . ";
    private const string SixQuarterTriplets = ":4 3.6{tu 3} 5.6{tu 3} 7.6{tu 3} 3.5{tu 3} 5.5{tu 3} 7.5{tu 3} |";

    private static List<BeatPosition> InBar(int bar, int first, int count) => Enumerable.Range(first, count).Select(beat => Beat(bar, beat)).ToList();

    private static List<Beat> Beats(Score score, int bar, int voice = 0) => [.. score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats];

    /// <summary>Each beat as "notes/inTimeOf" of its tuplet, "-" for a plain one.</summary>
    private static string Kinds(Score score, int bar, int voice = 0) => string.Join(" ",
        Beats(score, bar, voice).Select(beat => beat.TupletNumerator > 1 ? $"{beat.TupletNumerator}/{beat.TupletDenominator}" : "-"));

    [Theory]
    [InlineData(SixQuarterTriplets, 0, 6, 6, 4, "6/4 6/4 6/4 6/4 6/4 6/4")]
    [InlineData(":4 3.6{tu 3} 5.6{tu 3} r{tu 3} 3.5{tu 3} 5.5{tu 3} 7.5{tu 3} |", 0, 6, 6, 4, "6/4 6/4 6/4 6/4 6/4 6/4")]
    [InlineData(":16 3.6{tu 6} 5.6{tu 6} 7.6{tu 6} 3.5{tu 6} 5.5{tu 6} 7.5{tu 6} :4 3.6 5.6 7.6 |", 0, 6, 3, 2, "3/2 3/2 3/2 3/2 3/2 3/2 - - -")]
    [InlineData(":16 3.6{tu 3} 5.6{tu 3} 7.6{tu 3} 3.5 5.5 :4 3.6 5.6 7.6 |", 0, 5, 5, 4, "5/4 5/4 5/4 5/4 5/4 - - -")]
    [InlineData(":16 3.5 5.5 3.6{tu 3} 5.6{tu 3} 7.6{tu 3} :4 3.6 5.6 7.6 |", 0, 5, 5, 4, "5/4 5/4 5/4 5/4 5/4 - - -")]
    public void InAFullBar_TheSelectedBeatsBecomeTheNewGroups_InOneUndoStep(string bars, int first, int count, int notes, int inTimeOf, string kinds)
    {
        var score = TestSongs.FromAlphaTex(Header + bars);
        var noteCounts = Beats(score, 0).Select(beat => beat.Notes.Count).ToList();

        var result = new ReplaceTupletCommand(InBar(0, first, count), notes, inTimeOf).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(kinds, Kinds(score, 0));
        Assert.Equal(noteCounts, Beats(score, 0).Select(beat => beat.Notes.Count));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Header + bars), new ReplaceTupletCommand(InBar(0, first, count), notes, inTimeOf));
    }

    [Fact]
    public void TiesIntoTheGroupAndOutOfItStay()
    {
        const string bars = ":4 3.6 3.6 3.6 3.6 | -.6{tu 3} 5.6{tu 3} 7.6{tu 3} 3.5{tu 3} 5.5{tu 3} 7.5{tu 3} | -.5 r r r |";
        var score = TestSongs.FromAlphaTex(Header + bars);

        var result = new ReplaceTupletCommand(InBar(1, 0, 6), 6, 4).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.True(Beats(score, 1)[0].Notes[0].IsTieDestination);
        Assert.True(Beats(score, 2)[0].Notes[0].IsTieDestination);
    }

    [Fact]
    public void InVoice2_Voice1StaysAsItIs()
    {
        // Two bars in each voice: with one, alphaTex puts the second voice into the next bar.
        string song = Header + "\\track \"G\" :4 1.1 1.1 1.1 1.1 | r.1 | \\voice " + SixQuarterTriplets + " r.1 |";
        var score = TestSongs.FromAlphaTex(song);

        var result = new ReplaceTupletCommand(Enumerable.Range(0, 6).Select(beat => new BeatPosition(0, 0, 0, 1, beat)).ToList(), 6, 4).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("6/4 6/4 6/4 6/4 6/4 6/4", Kinds(score, 0, 1));
        Assert.Equal("- - - -", Kinds(score, 0));
    }

    [Fact]
    public void PartOfASextupletInAFullBar_IsRefused_AndNothingChanges()
    {
        const string bars = ":16 3.6{tu 6} 5.6{tu 6} 7.6{tu 6} 3.5{tu 6} 5.5{tu 6} 7.5{tu 6} :4 3.6 5.6 7.6 |";
        var score = TestSongs.FromAlphaTex(Header + bars);
        var before = EditTestHelper.SavedContent(score);

        var result = new ReplaceTupletCommand(InBar(0, 0, 3), 3, 2).Apply(score);

        Assert.False(result.Success);
        Assert.Equal(NoRoom, result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void DupletsWithARestBehind_BecomeAnotherGroup_AndTheOldOnesLeftArePlain()
    {
        const string duplets = "\\title \"T\" . \\ts 9 8 :8 3.6{tu (2 3)} 5.6{tu (2 3)} 7.6{tu (2 3)} 3.5{tu (2 3)} r r r |";
        var score = TestSongs.FromAlphaTex(duplets);

        var result = new ReplaceTupletCommand(InBar(0, 0, 3), 3, 2).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.StartsWith("3/2 3/2 3/2 - -", Kinds(score, 0));
    }
}
