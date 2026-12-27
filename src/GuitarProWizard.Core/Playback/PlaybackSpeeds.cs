namespace GuitarProWizard.Core.Playback;

/// <summary>The one list of playing speeds the Start area's Now playing bar and the Editor both offer, in percent of the song's tempo.</summary>
public static class PlaybackSpeeds
{
    private const int StepPercent = 10;
    private const int PracticeSpeedPercent = 85;

    /// <summary>50 to 150 in tens, plus 85 (the practice speed between 80 and 90), slowest first.</summary>
    public static IReadOnlyList<int> Choices { get; } =
    [
        .. Enumerable.Range(0, ((PlaybackEngine.FastestSpeedPercent - PlaybackEngine.SlowestSpeedPercent) / StepPercent) + 1)
            .Select(step => PlaybackEngine.SlowestSpeedPercent + (step * StepPercent))
            .Append(PracticeSpeedPercent)
            .Order(),
    ];

    /// <summary>
    /// The speed that Slower and Faster count from: the one heard while the speed trainer runs (the player says 0 while the sounds still load), else the
    /// one of the speed list.
    /// </summary>
    public static int SteppedFrom(bool isTrainerRunning, int playerPercent, int chosenPercent) => isTrainerRunning && playerPercent > 0 ? playerPercent : chosenPercent;

    /// <summary>The choice <paramref name="steps"/> places slower (negative) or faster than the choice closest to <paramref name="percent"/>; the ends stay.</summary>
    public static int Step(int percent, int steps)
    {
        int closest = 0;
        for (int index = 1; index < Choices.Count; index++)
        {
            if (Math.Abs(Choices[index] - percent) < Math.Abs(Choices[closest] - percent))
            {
                closest = index;
            }
        }

        return Choices[Math.Clamp(closest + steps, 0, Choices.Count - 1)];
    }
}
