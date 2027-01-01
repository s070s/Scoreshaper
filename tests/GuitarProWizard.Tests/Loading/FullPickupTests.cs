using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A first bar that is marked as a pickup and is as long as a full bar is a normal bar.</summary>
[Collection(AlphaTabCollection.Name)]
public class FullPickupTests
{
    private const string FullBarWithRestingTrack =
        "\\title \"P\" . \\track \"A\" \\ac :4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 \\track \"B\" r.1 | :4 3.6 3.6 3.6 3.6 |";

    private static Score Opened(string alphaTex) => ScoreReader.Load(TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(alphaTex)));

    private static SelectedItem Item(int bar, int beat) => new(new BeatPosition(1, 0, bar, 0, beat), null);

    [Fact]
    public void AFullFirstBarMarkedAsPickup_OpensWithoutTheMark_AndSoDoesAPartThatRestsThere()
    {
        var score = Opened(FullBarWithRestingTrack);

        Assert.False(score.MasterBars[0].IsAnacrusis);
        Assert.Equal(3840, score.MasterBars[1].Start);
        var part = NewPart.Build(score, [Item(0, 0), Item(1, 0), Item(1, 1), Item(1, 2), Item(1, 3)], out string problem);
        Assert.Equal("", problem);
        Assert.Equal(3840, TestSongs.RoundTrip(part!).MasterBars[0].CalculateDuration());
    }

    [Fact]
    public void OnlyAWholeBarRestUnderTheMark_OpensAsAFullBar()
    {
        var score = Opened("\\title \"P\" . \\track \"A\" \\ac r.1 | :4 0.6 0.6 0.6 0.6 |");

        Assert.False(score.MasterBars[0].IsAnacrusis);
        Assert.Equal(3840, score.MasterBars[0].CalculateDuration());
        Assert.Equal(3840, score.MasterBars[1].Start);
    }

    [Fact]
    public void APickupOfOneQuarter_KeepsItsMarkAndLength()
    {
        var score = Opened("\\title \"P\" . \\track \"A\" \\ac :4 0.6 | 0.6.1 \\track \"B\" r.1 | r.1 |");

        Assert.True(score.MasterBars[0].IsAnacrusis);
        Assert.Equal(960, score.MasterBars[0].CalculateDuration());
    }
}
