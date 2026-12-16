using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>SS-ED3 bar lines and bar numbers: inserting before a pickup bar, the double barline, the bar number display.</summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3BarTests
{
    private const string Song = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    private static Score Open() => TestSongs.FromAlphaTex(Song);

    [Fact]
    public void InsertingBeforeAPickupBar_IsRefusedWithAPlainSentence_AndTheSongStaysSaveable()
    {
        var score = Open();
        Assert.True(new PickupBarCommand(4).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);

        var result = new InsertBarsCommand(0, 1).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("The first bar is a pickup bar, so no bar can go before it: take the pickup off first, or insert after it.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.True(TestSongs.RoundTrip(score).MasterBars[0].IsAnacrusis);
        Assert.True(new InsertBarsCommand(1, 1).Apply(score).Success);
        Assert.True(TestSongs.RoundTrip(score).MasterBars[0].IsAnacrusis);
    }
}
