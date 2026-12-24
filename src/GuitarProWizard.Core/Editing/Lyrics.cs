using System.Globalization;
using System.Text;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Lyrics typed as one text: a space (or a line break) splits words, a hyphen ends a syllable inside a word ("hel-lo" is "hel-" and "lo"; alphaTab draws a dash line
/// after a syllable that ends in a hyphen), an underscore is an extension line, and a lone "-" skips one note. A syllable has at most <see cref="MostCharacters"/> characters.
/// </summary>
public static class LyricsText
{
    public const int MostCharacters = 200;

    /// <summary>Guitar Pro and alphaTab keep up to five lines of lyrics on a beat; each line is a verse.</summary>
    public const int MostVerses = 5;

    public const string Extension = "_";

    private const string SkipWord = "-";
    private const char Hyphen = '-';
    private const int MostLeftOverListed = 10;
    private const int MostShownOfASyllable = 12;

    /// <summary>"" when the text may be lyrics (an empty one is good: it clears the verse), else the plain sentence that says why not.</summary>
    public static string Problem(string text)
    {
        if (text.Any(character => char.IsControl(character) && !char.IsWhiteSpace(character)))
        {
            return "The lyrics are plain text: they cannot have control characters other than spaces, tabs and line breaks.";
        }

        string tooLong = Split(text).FirstOrDefault(syllable => syllable is not null && syllable.Length > MostCharacters) ?? "";
        return tooLong.Length == 0
            ? ""
            : $"A syllable can have at most {MostCharacters} characters; \"{tooLong[..MostShownOfASyllable]}…\" has {tooLong.Length}.";
    }

    /// <summary>The syllables of the text in order; null is "skip this note". Line breaks are spaces.</summary>
    public static List<string?> Split(string text)
    {
        var syllables = new List<string?>();
        foreach (string word in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            if (word == SkipWord)
            {
                syllables.Add(null);
                continue;
            }

            var current = new StringBuilder();
            foreach (char character in word)
            {
                current.Append(character);
                if (character == Hyphen && current.Length > 1)
                {
                    syllables.Add(current.ToString());
                    current.Clear();
                }
            }

            if (current.Length > 0)
            {
                syllables.Add(current.ToString());
            }
        }

        return syllables;
    }

    /// <summary>
    /// The beats of the staff's first voice that the verse's text is read from and written to, from the bar on: a beat with notes that is not only the
    /// end of a tie, and any beat that has words of the verse already (an opened song can have them under a held note or a rest).
    /// </summary>
    public static List<Beat> Targets(Staff staff, int fromBar, int verse)
    {
        var beats = new List<Beat>();
        foreach (var bar in staff.Bars.Skip(fromBar))
        {
            if (bar.Voices.Count > 0)
            {
                beats.AddRange(bar.Voices[0].Beats.Where(beat => TakesASyllable(beat) || LineOf(beat, verse).Length > 0));
            }
        }

        return beats;
    }

    /// <summary>The verse as one text, one line for each bar that has syllables; a note with no syllable is a "-" (a skip) and the skips at the end are left off.</summary>
    public static string Read(Staff staff, int verse, int fromBar)
    {
        var lines = new List<string>();
        var tokens = new List<(string Text, bool IsSkip)>();
        int currentBar = -1;
        foreach (var beat in Targets(staff, fromBar, verse))
        {
            if ((int)beat.Voice.Bar.Index != currentBar)
            {
                AddLine(lines, tokens);
                currentBar = (int)beat.Voice.Bar.Index;
            }

            string line = LineOf(beat, verse);
            tokens.Add(line.Length == 0 ? (SkipWord, true) : (line, false));
        }

        AddLine(lines, tokens);
        return TrimSkipsAtEnd(string.Join("\r\n", lines));
    }

    /// <summary>The verse's text on a beat, "" when it has none.</summary>
    public static string LineOf(Beat beat, int verse) => beat.Lyrics is { } lines && verse < lines.Count ? lines[verse] ?? "" : "";

    /// <summary>Sets one verse of a beat (null or "" takes it off), keeping the other verses; the beat has no lyrics at all when no verse is left.</summary>
    public static void SetLine(Beat beat, int verse, string? text)
    {
        var lines = beat.Lyrics?.ToList() ?? [];
        if (string.IsNullOrEmpty(text) && verse >= lines.Count)
        {
            return;
        }

        while (lines.Count <= verse)
        {
            lines.Add("");
        }

        lines[verse] = text ?? "";
        while (lines.Count > 0 && string.IsNullOrEmpty(lines[^1]))
        {
            lines.RemoveAt(lines.Count - 1);
        }

        beat.Lyrics = lines.Count == 0 ? null : [.. lines];
    }

    /// <summary>The plain sentence about syllables that found no beat, "" when none were left over.</summary>
    public static string LeftOverSentence(IReadOnlyList<string> leftOver)
    {
        if (leftOver.Count == 0)
        {
            return "";
        }

        string listed = string.Join(", ", leftOver.Take(MostLeftOverListed).Select(syllable => $"\"{syllable}\""));
        string more = leftOver.Count > MostLeftOverListed ? $" and {leftOver.Count - MostLeftOverListed} more" : "";
        string count = leftOver.Count == 1 ? "1 syllable has" : $"{leftOver.Count.ToString(CultureInfo.InvariantCulture)} syllables have";
        return $"{count} no note left to go on, so it was left out: {listed}{more}.";
    }

    internal static bool TakesASyllable(Beat beat) => beat.Notes.Count > 0 && !beat.Notes.All(note => note.IsTieDestination);

    private static void AddLine(List<string> lines, List<(string Text, bool IsSkip)> tokens)
    {
        if (tokens.Count == 0)
        {
            return;
        }

        var line = new StringBuilder();
        for (int index = 0; index < tokens.Count; index++)
        {
            var (text, isSkip) = tokens[index];
            bool joins = index > 0 && !isSkip && !tokens[index - 1].IsSkip && tokens[index - 1].Text.EndsWith(Hyphen);
            line.Append(index == 0 || joins ? "" : " ").Append(text);
        }

        lines.Add(line.ToString());
        tokens.Clear();
    }

    private static string TrimSkipsAtEnd(string text)
    {
        string trimmed = text.TrimEnd(' ', '\r', '\n');
        while (trimmed.EndsWith(" -", StringComparison.Ordinal) || trimmed.EndsWith("\n-", StringComparison.Ordinal))
        {
            trimmed = trimmed[..^1].TrimEnd(' ', '\r', '\n');
        }

        return trimmed == SkipWord ? "" : trimmed;
    }
}

/// <summary>Where the syllables of a text go: each takes the next beat from the bar on; the syllables that find no beat are left over.</summary>
internal sealed record LyricsPlan(IReadOnlyList<(Beat Beat, string? Syllable)> Placed, IReadOnlyList<string> LeftOver)
{
    public static LyricsPlan Make(Staff staff, int fromBar, int verse, IReadOnlyList<string?> syllables)
    {
        var beats = LyricsText.Targets(staff, fromBar, verse);
        var placed = syllables.Take(beats.Count).Select((syllable, index) => (beats[index], syllable)).ToList();
        var leftOver = syllables.Skip(beats.Count).Select(syllable => syllable ?? "-").ToList();
        return new LyricsPlan(placed, leftOver);
    }
}

/// <summary>
/// Puts the lyrics of one verse (0 to 4) of a track on its beats from a bar on, as one undo step named "Add lyrics", "Change lyrics" or "Clear lyrics". The verse is
/// replaced from that bar to the end of the song (the other verses and the bars before stay); an empty text clears it. The syllables go on the beats with notes in the first
/// voice of the track (rests and tied notes are skipped unless they have words of the verse already); syllables with no beat left are left out and the result says which.
/// </summary>
public sealed class SetLyricsCommand(int track, int verse, int fromBar, string text) : IEditCommand
{
    private readonly List<(Beat Beat, string[]? Lines)> before = [];
    private string name = "Change lyrics";

    public string Description => name;

    public EditResult Apply(Score score)
    {
        string problem = LyricsText.Problem(text);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        if (track < 0 || track >= score.Tracks.Count || score.Tracks[track].Staves.Count == 0)
        {
            return EditResult.Refused("That track is no longer in the song.");
        }

        if (verse < 0 || verse >= LyricsText.MostVerses)
        {
            return EditResult.Refused($"A verse is a number from 1 to {LyricsText.MostVerses}.");
        }

        var staff = score.Tracks[track].Staves[0];
        if (fromBar < 0 || fromBar >= staff.Bars.Count)
        {
            return EditResult.Refused($"There is no bar {fromBar + 1}.");
        }

        var syllables = LyricsText.Split(text);
        var targets = LyricsText.Targets(staff, fromBar, verse);
        bool hadLyrics = targets.Any(beat => LyricsText.LineOf(beat, verse).Length > 0);
        if (syllables.Count == 0 && !hadLyrics)
        {
            return EditResult.Refused($"Verse {verse + 1} has no lyrics from bar {fromBar + 1} to clear.");
        }

        var plan = LyricsPlan.Make(staff, fromBar, verse, syllables);
        name = syllables.Count == 0 ? "Clear lyrics" : hadLyrics ? "Change lyrics" : "Add lyrics";
        before.Clear();
        before.AddRange(targets.Select(beat => (beat, beat.Lyrics?.ToArray())));
        foreach (var beat in targets)
        {
            LyricsText.SetLine(beat, verse, null);
        }

        foreach (var (beat, syllable) in plan.Placed)
        {
            LyricsText.SetLine(beat, verse, syllable);
        }

        var changedBars = before.Where(entry => !SameLines(entry.Lines, entry.Beat.Lyrics)).Select(entry => (int)entry.Beat.Voice.Bar.Index).Distinct().ToList();
        return new EditResult(true, LyricsText.LeftOverSentence(plan.LeftOver), changedBars);
    }

    public void Undo(Score score)
    {
        foreach (var (beat, lines) in before)
        {
            beat.Lyrics = lines is null ? null : [.. lines];
        }
    }

    private static bool SameLines(string[]? old, IEnumerable<string>? now) => (old ?? []).SequenceEqual(now ?? []);
}
