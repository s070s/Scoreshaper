using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Playback;

public class SpeedTrainerTests
{
    private static readonly string[] RefusedTops = ["", "49", "151", "abc", "-80", "9.5"];

    [Fact]
    public void SpeedAtPass_GoesUpFivePercentEachPass_AndStaysAtTheTop()
    {
        var trainer = new SpeedTrainer(70, 100);

        Assert.Equal([70, 75, 80, 85, 90, 95, 100, 100, 100], Enumerable.Range(0, 9).Select(trainer.SpeedAtPass));
    }

    [Fact]
    public void SpeedAtPass_StopsAtATopThatIsNotOnAStep_AndAStartAtOrAboveTheTopStaysThere()
    {
        Assert.Equal([50, 55, 58, 58], Enumerable.Range(0, 4).Select(new SpeedTrainer(50, 58).SpeedAtPass));
        Assert.Equal([120, 120], Enumerable.Range(0, 2).Select(new SpeedTrainer(120, 100).SpeedAtPass));
        Assert.Equal(150, new SpeedTrainer(145, 150).SpeedAtPass(3));
    }

    [Fact]
    public void DefaultTop_IsOneHundred_AndCheckTopAcceptsWholeNumbersFromFiftyToOneFifty()
    {
        Assert.Equal(100, SpeedTrainer.DefaultTopPercent);
        Assert.Equal("", SpeedTrainer.CheckTop("50"));
        Assert.Equal("", SpeedTrainer.CheckTop(" 150 "));
        Assert.All(RefusedTops, text => Assert.NotEqual("", SpeedTrainer.CheckTop(text)));
    }
}
