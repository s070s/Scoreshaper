using System.Globalization;
using System.Text.RegularExpressions;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// The instrument or player named on the line above a row of a text tab ("Gtr. 2", "Rhythm Guitar", "Bass"). <see cref="Identity"/> is the same for
/// two spellings of one name; a line that also names a section ("Bass Solo") cannot begin a track.
/// </summary>
internal sealed record TextTabRowName(string Identity, int Number, string Text, bool CanBeginTrack)
{
    private const int LongestLine = 30;
    private const string Guitar = "guitar";
    private const string Solo = "solo";

    private static readonly string[] InstrumentWords = [Guitar, "gtr", "gtrs", "guit", "bass", "lead", "rhythm", "acoustic"];
    private static readonly string[] GuitarSpellings = ["gtr", "gtrs", "guit"];

    // "Solo Guitar" is a player, "Guitar Solo" a section: solo names a player only directly in front of one of these.
    private static readonly string[] WordsAfterSolo = [Guitar, "gtr", "guit", "bass"];
    private static readonly string[] SectionWords = ["intro", "verse", "chorus", "refrain", "bridge", Solo, "interlude", "breakdown", "outro", "ending", "riff", "lick", "fill"];
    private static readonly Regex Words = new("[A-Za-z]+|[0-9]+", RegexOptions.CultureInvariant);

    /// <summary>The name a line says, or null when it is long or has no word for an instrument or a player.</summary>
    public static TextTabRowName? Read(string line)
    {
        string text = line.Trim();
        if (text.Length > LongestLine)
        {
            return null;
        }

        var matches = Words.Matches(text).ToList();
        var words = matches.Select(match => match.Value.ToLowerInvariant()).ToList();
        var named = Enumerable.Range(0, words.Count)
            .Where(index => InstrumentWords.Contains(words[index]) || IsSoloPlayer(text, matches, index))
            .ToList();
        if (named.Count == 0)
        {
            return null;
        }

        int number = 0;
        int last = named[^1];
        foreach (int index in named.Where(index => index + 1 < words.Count))
        {
            if (int.TryParse(words[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int found))
            {
                number = found;
                last = Math.Max(last, index + 1);
            }
        }

        var kinds = named.Select(index => GuitarSpellings.Contains(words[index]) ? Guitar : words[index]).Distinct().Order().ToList();
        // "Lead" is "Lead guitar": the word guitar says nothing beside another word.
        if (kinds.Count > 1)
        {
            kinds.Remove(Guitar);
        }

        bool isSection = Enumerable.Range(0, words.Count).Any(index => SectionWords.Contains(words[index]) && !named.Contains(index));
        int start = matches[named[0]].Index;
        string written = text[start..(matches[last].Index + matches[last].Length)];
        return new TextTabRowName($"{string.Join(' ', kinds)} {number}", number, written, !isSection || number > 0);
    }

    /// <summary>"Solo Guitar", with only blanks between: in "Solo (Gtr. 2)" the word names the section.</summary>
    private static bool IsSoloPlayer(string text, List<Match> matches, int index)
    {
        if (!matches[index].Value.Equals(Solo, StringComparison.OrdinalIgnoreCase) || index + 1 >= matches.Count)
        {
            return false;
        }

        var next = matches[index + 1];
        int end = matches[index].Index + matches[index].Length;
        return WordsAfterSolo.Contains(next.Value.ToLowerInvariant()) && string.IsNullOrWhiteSpace(text[end..next.Index]);
    }
}
