namespace GuitarProWizard.Core.Playback;

/// <summary>What a screen reader hears after a playback key of the Editor.</summary>
public static class PlaySettingWords
{
    public static string Speed(int percent)
    {
        string words = $"Speed {percent} percent";
        if (percent == PlaybackEngine.SlowestSpeedPercent)
        {
            return $"{words}, the slowest";
        }

        return percent == PlaybackEngine.FastestSpeedPercent ? $"{words}, the fastest" : words;
    }

    public static string Loop(bool isOn) => $"Loop {OnOrOff(isOn)}";

    public static string Metronome(bool isOn) => $"Metronome {OnOrOff(isOn)}";

    public static string CountIn(bool isOn) => $"Count-in {OnOrOff(isOn)}";

    private static string OnOrOff(bool isOn) => isOn ? "on" : "off";
}
