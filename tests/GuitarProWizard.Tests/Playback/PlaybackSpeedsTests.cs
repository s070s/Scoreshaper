using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Playback;

public sealed class PlaybackSpeedsTests
{
    [Fact]
    public void Choices_AreFiftyToOneFiftyInTensPlusEightyFive_SlowestFirst()
    {
        Assert.Equal([50, 60, 70, 80, 85, 90, 100, 110, 120, 130, 140, 150], PlaybackSpeeds.Choices);
    }

    [Theory]
    [InlineData(100, 1, 110)]
    [InlineData(80, 1, 85)]
    [InlineData(85, 1, 90)]
    [InlineData(85, -1, 80)]
    [InlineData(150, 1, 150)]
    [InlineData(50, -1, 50)]
    [InlineData(95, 1, 100)]
    public void Step_MovesOneChoiceFromTheClosestOne(int from, int steps, int expected)
    {
        Assert.Equal(expected, PlaybackSpeeds.Step(from, steps));
    }

    [Fact]
    public void PracticeSpeeds_AreAllInTheList()
    {
        int[] startAreaSpeeds = [70, 85, 100];

        Assert.All(startAreaSpeeds, speed => Assert.Contains(speed, PlaybackSpeeds.Choices));
    }


    [Theory]
    [InlineData(true, 90, 1, 100)]
    [InlineData(true, 90, -1, 85)]
    [InlineData(true, 0, 1, 70)]
    [InlineData(false, 90, 1, 70)]
    public void SlowerAndFaster_CountFromTheSpeedThatIsHeard(bool isTrainerRunning, int playerPercent, int steps, int expected)
    {
        int from = PlaybackSpeeds.SteppedFrom(isTrainerRunning, playerPercent, chosenPercent: 60);

        Assert.Equal(expected, PlaybackSpeeds.Step(from, steps));
    }
}
