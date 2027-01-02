using System.Globalization;
using System.Text;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Music;

/// <summary>
/// Track rule (spec 7.1): empty or "All" = all tracks; families (Guitars, Bass, Drums, Keys, Vocals, Strings,
/// Winds, Synth, Other); track numbers "#1", "#2-4" (1-based); name text in quotes "Lead" (contains, any case);
/// combined with commas. OWNER: module C.
/// </summary>
public sealed class TrackRule
{
    /// <summary>What every box with a comma list says about a comma at the end or two in a row.</summary>
    public const string EmptyPartProblem = "There is an empty part between commas. Remove the extra comma.";

    private const string AllWord = "All";
    private const char Quote = '"';
    private const char PartSeparator = ',';
    private const char NumberSign = '#';
    private const char RangeDash = '-';

    private readonly HashSet<InstrumentFamily> families = [];
    private readonly List<(int First, int Last)> trackNumberRanges = [];
    private readonly List<string> nameTexts = [];

    public bool IsAll { get; private set; }

    /// <summary>True when the rule picks tracks by family, such as "Bass".</summary>
    public bool NamesFamily => families.Count > 0;

    /// <summary>True when the rule picks tracks by number, such as "#2".</summary>
    public bool NamesNumber => trackNumberRanges.Count > 0;

    public static bool TryParse(string? text, out TrackRule rule, out string error)
    {
        rule = new TrackRule();
        error = "";
        if (string.IsNullOrWhiteSpace(text))
        {
            rule.IsAll = true;
            return true;
        }

        if (!TrySplitParts(text, out var parts, out error))
        {
            return false;
        }

        foreach (string part in parts)
        {
            error = rule.AddPart(part);
            if (error.Length > 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Parses or throws FormatException with a clear message.</summary>
    public static TrackRule Parse(string? text)
    {
        if (!TryParse(text, out var rule, out string error))
        {
            throw new FormatException(error);
        }

        return rule;
    }

    public bool Matches(Track track)
    {
        if (IsAll)
        {
            return true;
        }

        int trackNumber = SongTrackNumbers.Of(track);
        if (trackNumberRanges.Any(range => trackNumber >= range.First && trackNumber <= range.Last))
        {
            return true;
        }

        string name = track.Name ?? "";
        if (nameTexts.Any(nameText => TrackNameText.IsIn(nameText, name)))
        {
            return true;
        }

        return families.Count > 0 && families.Contains(SongFamilies.Of(track));
    }

    /// <summary>The quoted names that are in no track name of the score.</summary>
    public IReadOnlyList<string> NamesWithoutTrack(Score score) =>
        nameTexts.Where(nameText => !score.Tracks.Any(track => TrackNameText.IsIn(nameText, track.Name ?? ""))).ToList();

    /// <summary>0-based indexes of matching tracks, in score order.</summary>
    public IReadOnlyList<int> Select(Score score)
    {
        var indexes = new List<int>();
        for (int index = 0; index < score.Tracks.Count; index++)
        {
            if (Matches(score.Tracks[index]))
            {
                indexes.Add(index);
            }
        }

        return indexes;
    }

    /// <summary>Splits on commas outside quotes, so "Keys, 2" in quotes stays one part.</summary>
    private static bool TrySplitParts(string text, out List<string> parts, out string error)
    {
        parts = [];
        error = "";
        var current = new StringBuilder();
        bool insideQuotes = false;
        foreach (char character in text)
        {
            if (character == Quote)
            {
                insideQuotes = !insideQuotes;
            }

            if (character == PartSeparator && !insideQuotes)
            {
                parts.Add(current.ToString().Trim());
                current.Clear();
                continue;
            }

            current.Append(character);
        }

        parts.Add(current.ToString().Trim());
        if (insideQuotes)
        {
            error = "A quote is opened but not closed. Put track name text between two quotes, like \"Lead\".";
            return false;
        }

        if (parts.Any(part => part.Length == 0))
        {
            error = EmptyPartProblem;
            return false;
        }

        return true;
    }

    /// <summary>Adds one comma-separated part. Returns "" or a plain-language problem.</summary>
    private string AddPart(string part)
    {
        if (string.Equals(part, AllWord, StringComparison.OrdinalIgnoreCase))
        {
            IsAll = true;
            return "";
        }

        if (part[0] == Quote)
        {
            return AddNameText(part);
        }

        if (part[0] == NumberSign)
        {
            return AddTrackNumbers(part);
        }

        if (InstrumentFamilies.TryParse(part, out var family))
        {
            families.Add(family);
            return "";
        }

        return $"\"{part}\" is not a valid track choice. Use All, a family ({InstrumentFamilies.NameList()}), "
            + "a track number like #2 or #2-4, or name text in quotes like \"Lead\".";
    }

    private string AddNameText(string part)
    {
        bool closedAtEnd = part.Length >= 2 && part[^1] == Quote;
        if (!closedAtEnd)
        {
            return $"{part} has text after the closing quote. Write name text like \"Lead\".";
        }

        string nameText = part[1..^1];
        if (nameText.Trim().Length == 0)
        {
            return "The quotes are empty. Put part of a track name between them, like \"Lead\".";
        }

        // "Lead" "Bass" is two names without their comma; one quoted word inside a name is part of the name.
        if (nameText.Replace(" ", "", StringComparison.Ordinal).Contains("\"\"", StringComparison.Ordinal))
        {
            return "Put a comma between two names, like \"Lead\", \"Bass\".";
        }

        nameTexts.Add(nameText);
        return "";
    }

    private string AddTrackNumbers(string part)
    {
        string numbersText = part[1..];
        string[] pieces = numbersText.Split(RangeDash);
        if (pieces.Length > 2)
        {
            return $"\"{part}\" is not a valid track number. Use #2 or #2-4.";
        }

        if (!TryReadTrackNumber(pieces[0], out int first) || !TryReadTrackNumber(pieces[^1], out int last))
        {
            return $"\"{part}\" is not a valid track number. Track numbers start at 1, like #1 or #2-4.";
        }

        if (first > last)
        {
            return $"In \"{part}\" the first track number is bigger than the second. Write it like #2-4.";
        }

        trackNumberRanges.Add((first, last));
        return "";
    }

    private static bool TryReadTrackNumber(string text, out int number)
    {
        bool isNumber = int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out number);
        return isNumber && number >= 1;
    }
}
