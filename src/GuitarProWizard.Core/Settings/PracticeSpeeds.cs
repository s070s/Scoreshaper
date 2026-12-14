namespace GuitarProWizard.Core.Settings;

/// <summary>Reads the practice speeds text ("70, 85, 100") into percentages, slowest first.</summary>
public static class PracticeSpeeds
{
    public const int FullSpeed = 100;
    public const int Slowest = 10;
    public const int Fastest = 400;
    public const int MostSpeeds = 8;

    public static bool TryParse(string? text, out List<int> speeds, out string error)
    {
        speeds = [];
        error = "";
        var parts = (text ?? "").Split([',', ' ', '%'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            error = "Enter at least one speed, for example 100 or 70, 85, 100.";
            return false;
        }

        foreach (string part in parts)
        {
            if (!int.TryParse(part, out int speed) || speed < Slowest || speed > Fastest)
            {
                error = $"\"{part}\" is not a speed from {Slowest} to {Fastest} (percent of the song's tempo).";
                return false;
            }

            if (!speeds.Contains(speed))
            {
                speeds.Add(speed);
            }
        }

        if (speeds.Count > MostSpeeds)
        {
            error = $"Use at most {MostSpeeds} speeds.";
            return false;
        }

        speeds.Sort();
        return true;
    }

    /// <summary>The speeds to use, or just 100 % when the text cannot be read (the settings check reports that).</summary>
    public static List<int> Read(string? text) => TryParse(text, out List<int> speeds, out _) ? speeds : [FullSpeed];

    /// <summary>True when the speed-up file can be made: it plays the part at each speed, so it needs at least two.</summary>
    public static bool HasSeveral(string? text) => Read(text).Count > 1;
}
