using System.Globalization;

namespace GuitarProWizard.Core.Playback;

/// <summary>
/// The Editor's speed trainer (Play menu, "Speed trainer…"): a loop that speeds up by <see cref="StepPercent"/> each time round, from the speed shown in the speed list
/// (<see cref="StartPercent"/>) to a top speed (<see cref="TopPercent"/>), where the loop goes on. Only the first pass has a count-in; the loop's own going round never has one.
/// </summary>
public sealed record SpeedTrainer(int StartPercent, int TopPercent)
{
    /// <summary>How much faster each pass is, in percent of the song's tempo (fixed).</summary>
    public const int StepPercent = 5;

    /// <summary>The top speed the window opens with.</summary>
    public const int DefaultTopPercent = 100;

    /// <summary>The speed of a pass (0 is the first): the start speed, then five more each pass, never above the top. A start at or above the top stays at the start.</summary>
    public int SpeedAtPass(int pass)
    {
        int speed = StartPercent + (Math.Max(0, pass) * StepPercent);
        int most = Math.Max(StartPercent, TopPercent);
        return Math.Clamp(Math.Min(speed, most), PlaybackEngine.SlowestSpeedPercent, PlaybackEngine.FastestSpeedPercent);
    }

    /// <summary>
    /// "" when the text is a top speed the trainer takes (a whole number from the slowest to the fastest speed, above the speed it starts at), else the
    /// sentence that says what to do.
    /// </summary>
    public static string CheckTop(string text, int startPercent)
    {
        bool isSpeed = int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int percent)
            && percent is >= PlaybackEngine.SlowestSpeedPercent and <= PlaybackEngine.FastestSpeedPercent;
        if (!isSpeed)
        {
            return $"Type a number from {PlaybackEngine.SlowestSpeedPercent} to {PlaybackEngine.FastestSpeedPercent}.";
        }

        return percent > startPercent
            ? ""
            : string.Create(CultureInfo.InvariantCulture, $"The loop starts at {startPercent}%. Type a higher top speed, or choose a slower speed in the speed list first.");
    }
}
