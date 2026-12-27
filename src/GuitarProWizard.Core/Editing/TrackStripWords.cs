using System.Globalization;

namespace GuitarProWizard.Core.Editing;

/// <summary>What a screen reader reads in the track strip where the screen says it by a look or by a short sign.</summary>
public static class TrackStripWords
{
    /// <summary>The name of a track's button: the track, and that it is the active one (the one new notes go to).</summary>
    public static string SpokenName(string trackName, bool isActive) => isActive ? $"{trackName}, active track" : trackName;

    /// <summary>The place of the pan slider (-100 to 100, 0 is the middle) in full words: "Left 38", "Centre", "Right 38".</summary>
    public static string Pan(int pan)
    {
        if (pan == TrackMixer.CentrePan)
        {
            return "Centre";
        }

        string side = pan < TrackMixer.CentrePan ? "Left" : "Right";
        return $"{side} {Math.Abs(pan).ToString(CultureInfo.InvariantCulture)}";
    }
}
