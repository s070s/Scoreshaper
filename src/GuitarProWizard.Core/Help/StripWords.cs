using GuitarProWizard.Core.Midi;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Help;

/// <summary>What a screen reader is told about the notes strip of the Start page.</summary>
public static class StripWords
{
    public static string Place(BarBeat place) => $"Bar {place.Bar}, beat {place.Beat}";

    /// <summary>"1st", "2nd", "3rd", "4th" … "11th", "21st".</summary>
    public static string Ordinal(int number)
    {
        bool isTeen = number % 100 is >= 11 and <= 13;
        string ending = (number % 10) switch
        {
            1 when !isTeen => "st",
            2 when !isTeen => "nd",
            3 when !isTeen => "rd",
            _ => "th",
        };
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{number}{ending}");
    }

    /// <summary>The marked bars; null when nothing is marked.</summary>
    public static string Marked(BarRange? range)
    {
        if (range is null)
        {
            return "No bars marked";
        }

        return range.FirstBar == range.LastBar ? $"Bar {range.FirstBar} marked" : $"Bars {range.FirstBar} to {range.LastBar} marked";
    }

    /// <summary>The bar in front of the time; only the time when there is no bar.</summary>
    public static string Status(string barText, string timeText) => barText.Length == 0 ? timeText : $"{barText}, {timeText}";
}
