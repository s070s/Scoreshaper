using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Taking bars out leaves each pedal as the bars that stay had it (Delete bars and the parts of a run).</summary>
[Collection(AlphaTabCollection.Name)]
public class PedalCutTests
{
    private const long BarTicks = 3840;

    // A piano of 12 bars with a pedal from bar 2 to the end of bar 5 and one over bars 8 and 9.
    private static Score TwoPedals(params (int FirstBar, int LastBar)[] pedals)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Keys\" \\instrument 0 " + string.Concat(Enumerable.Repeat(":4 c4 d4 e4 f4 | ", 12)));
        foreach (var (firstBar, lastBar) in pedals.Length > 0 ? pedals : [(2, 5), (8, 9)])
        {
            var result = new SustainPedalCommand(0, 0, (firstBar - 1) * BarTicks, lastBar * BarTicks, isOn: true).Apply(score);
            Assert.True(result.Success, result.Message);
        }

        return score;
    }

    private static List<(long Start, long? End)> Spans(Score score) =>
        [.. RollSustainPedals.SpansOf(score, 0, 0, RollTimeMap.From(score)).Select(span => (span.Start, span.End))];

    private static (long Start, long? End) Bars(int firstBar, int lastBar) => ((firstBar - 1) * BarTicks, lastBar * BarTicks);

    [Theory]
    [InlineData(3, 4, false)]
    [InlineData(3, 4, true)]
    [InlineData(2, 3, false)]
    [InlineData(2, 3, true)]
    [InlineData(4, 5, false)]
    [InlineData(4, 5, true)]
    public void DeletingBarsOfAPedal_LeavesItOverTheBarsThatStay_AlsoAfterSaveAndOpen(int firstBar, int lastBar, bool isOpenedFirst)
    {
        var score = TwoPedals();
        score = isOpenedFirst ? TestSongs.RoundTrip(score) : score;

        var result = new DeleteBarsCommand(firstBar - 1, lastBar - 1).Apply(score);

        Assert.True(result.Success, result.Message);
        List<(long, long?)> expected = [Bars(2, 3), Bars(6, 7)];
        Assert.Equal(expected, Spans(score));
        Assert.Equal(expected, Spans(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void DeletingFromOnePedalIntoTheNext_KeepsThemTwo()
    {
        var score = TwoPedals((2, 3), (5, 6));

        Assert.True(new DeleteBarsCommand(2, 4).Apply(score).Success);

        Assert.Equal([Bars(2, 2), Bars(3, 3)], Spans(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void DeletingEveryBar_LeavesNoPedal()
    {
        var score = TwoPedals((1, 3));

        Assert.True(new DeleteBarsCommand(0, 11).Apply(score).Success);

        Assert.Empty(score.Tracks[0].Staves[0].Bars[0].SustainPedals);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(3, 4)]
    [InlineData(0, 11)]
    public void Undo_GivesTheSameBytes(int first, int last) => EditTestHelper.AssertUndoRestoresBytes(TwoPedals(), new DeleteBarsCommand(first, last));

    [Theory]
    [InlineData(3, 4)]
    [InlineData(2, 3)]
    public void APartThatStartsOrEndsInsideAPedal_HasADownAndAnUpMark(int firstBar, int secondBar)
    {
        var pool = new BarPool(new ScoreSource(TestSongs.ToGuitarProBytes(TwoPedals())));

        var part = ScoreBuilder.Build(pool, [firstBar - 1, secondBar - 1], [0], new KeepSettings()).Score;

        // Read back: the bars of a fresh part still carry the song's own start ticks.
        Assert.Equal([Bars(1, 2)], Spans(TestSongs.RoundTrip(part)));
        Assert.Equal(SustainPedalMarkerType.Down, part.Tracks[0].Staves[0].Bars[0].SustainPedals[0].PedalType);
    }
}
