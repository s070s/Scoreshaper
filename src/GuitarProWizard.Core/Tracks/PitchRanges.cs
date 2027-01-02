using System.Text.RegularExpressions;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Tracks;

/// <summary>OWNER: module C. Parses "E1-B2, C3-B4, C5-" or builds Low/High from a split note.</summary>
public static class PitchRanges
{
    private const char RangeSeparator = ',';
    private const string LowLabel = "Low";
    private const string HighLabel = "High";
    private const string Example = "E1-B2, C3-B4, C5-";

    // "low-high" or open-ended "low-"; note names may hold a minus octave (C-1), so the regex finds the dash.
    private static readonly Regex RangePattern = new(
        @"^([A-Ga-g][#b]?-?[0-9]{1,2})\s*-\s*([A-Ga-g][#b]?-?[0-9]{1,2})?$", RegexOptions.CultureInvariant);

    public static bool TryParse(string text, out List<PitchRange> ranges, out string error)
    {
        ranges = [];
        error = "";
        if (string.IsNullOrWhiteSpace(text))
        {
            error = $"Enter note ranges, for example: {Example}";
            return false;
        }

        foreach (string part in text.Split(RangeSeparator))
        {
            if (string.IsNullOrWhiteSpace(part))
            {
                error = TrackRule.EmptyPartProblem;
                return false;
            }

            if (!TryParseRange(LookAlikeLetters.ToLatin(part.Trim()), out var range, out error))
            {
                return false;
            }

            error = OrderProblem(ranges, range);
            if (error.Length > 0)
            {
                return false;
            }

            ranges.Add(range);
        }

        return true;
    }

    /// <summary>Split note → "(Low)" below it and "(High)" from it upward.</summary>
    public static List<PitchRange> FromSplitNote(int splitPitch) =>
    [
        new PitchRange(LowLabel, MusicLimits.LowestMidiNumber, splitPitch - 1),
        new PitchRange(HighLabel, splitPitch, null),
    ];

    /// <summary>Index of the first range holding the pitch, or -1.</summary>
    public static int FindRange(IReadOnlyList<PitchRange> ranges, int pitch)
    {
        for (int index = 0; index < ranges.Count; index++)
        {
            var range = ranges[index];
            bool belowTop = range.High is null || pitch <= range.High;
            if (pitch >= range.Low && belowTop)
            {
                return index;
            }
        }

        return -1;
    }

    private static bool TryParseRange(string part, out PitchRange range, out string error)
    {
        range = new PitchRange("", 0, null);
        error = $"\"{part}\" is not a note range. Write ranges like {Example}";
        var match = RangePattern.Match(part);
        if (!match.Success)
        {
            return false;
        }

        string lowText = match.Groups[1].Value;
        string highText = match.Groups[2].Value;
        if (!NoteNames.TryParse(lowText, out int low))
        {
            return false;
        }

        int? high = null;
        if (highText.Length > 0)
        {
            if (!NoteNames.TryParse(highText, out int highPitch))
            {
                return false;
            }

            high = highPitch;
        }

        if (high < low)
        {
            error = $"In \"{part}\" the first note is higher than the second.";
            return false;
        }

        error = "";
        range = new PitchRange($"{lowText}-{highText}", low, high);
        return true;
    }

    /// <summary>Ranges must go from low to high without overlapping, so every note has exactly one place.</summary>
    private static string OrderProblem(List<PitchRange> earlierRanges, PitchRange range)
    {
        if (earlierRanges.Count == 0)
        {
            return "";
        }

        var previous = earlierRanges[^1];
        if (previous.High is null)
        {
            return $"The open range \"{previous.Label}\" must be the last range.";
        }

        if (range.Low <= previous.High)
        {
            return $"\"{range.Label}\" overlaps \"{previous.Label}\". List ranges from low to high without overlap.";
        }

        return "";
    }
}
