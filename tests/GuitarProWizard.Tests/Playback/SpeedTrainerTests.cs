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
        Assert.Equal("", SpeedTrainer.CheckTop("50", 49));
        Assert.Equal("", SpeedTrainer.CheckTop(" 150 ", 100));
        Assert.All(RefusedTops, text => Assert.NotEqual("", SpeedTrainer.CheckTop(text, 49)));
    }

    [Fact]
    public void CheckTop_RefusesATopThatIsNotAboveTheStartSpeed_AndSaysWhatToDo()
    {
        const string sentence = "The loop starts at 100%. Type a higher top speed, or choose a slower speed in the speed list first.";

        Assert.Equal(sentence, SpeedTrainer.CheckTop("100", 100));
        Assert.Equal(sentence, SpeedTrainer.CheckTop("80", 100));
        Assert.Equal("", SpeedTrainer.CheckTop("105", 100));
        Assert.Equal("", SpeedTrainer.CheckTop("100", 70));
    }
}
