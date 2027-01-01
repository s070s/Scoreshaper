using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Lyrics window (Note menu): one text box for each verse (Verse 1 to Verse 5), each opening with that verse's own lyrics from the cursor's bar
/// (one line for each bar that has syllables) and following From bar until it is typed in. OK puts the text of every verse that was changed on the beats with notes from the From bar; a verse left as it was is not touched,
/// and a verse emptied is taken off from that bar. One undo step.
/// </summary>
public static class LyricsTool
{
    /// <summary>The group of the tool in the Tools menus.</summary>
    public const string Group = "Text";

    internal const string BarKey = "bar";
    internal const string TextKeyStart = "text";

    private const int MostBars = 99999;

    /// <summary>The settings of the window.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(BarKey, "From bar", 1, 1, MostBars).Explained("The bar of the first syllable. It goes on the first note from this bar on; each next syllable goes on the next note."),
        .. Enumerable.Range(0, LyricsText.MostVerses).Select(verse => (ToolField.MultilineText(TextKey(verse), VerseName(verse), "", LyricsText.Problem) with { HasLineLabels = true })
            .Explained("A space splits words and a hyphen splits syllables (hel-lo). An underscore is an extension line and a lone - skips a note. A + puts two words on one note (te+a). A line break is a space. Rests, held notes and grace notes are skipped. Empty the box to take the verse off from the From bar; a verse you leave as it is stays as it is.")),
    ];

    /// <summary>The window never remembers what was typed: it always opens with the song's own lyrics.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [.. Fields.Select(field => field.Key)];

    /// <summary>The window opens at the cursor's bar with each verse's own lyrics from there.</summary>
    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen)
    {
        int bar = Math.Min(screen.Cursor.Bar, screen.Score.MasterBars.Count - 1);
        var staff = screen.Score.Tracks[screen.Cursor.Track].Staves[0];
        var start = new List<(string Key, string Text)> { (BarKey, (bar + 1).ToString(CultureInfo.InvariantCulture)) };
        start.AddRange(Enumerable.Range(0, LyricsText.MostVerses).Select(verse => (TextKey(verse), LyricsText.Read(staff, verse, bar))));
        return start;
    }

    /// <summary>
    /// The verse boxes follow From bar: a box that was not typed in gets the words the track has from the new bar, so the words of the old bar are never
    /// written over it. Called once when the window opens; the function it gives is asked after every change.
    /// </summary>
    public static Func<ToolValues, IReadOnlyList<(string Key, string Text)>> FollowFromBar(EditorScreen screen)
    {
        var staff = screen.Score.Tracks[screen.Cursor.Track].Staves[0];
        // What the window itself put in the boxes: a box that differs from it was typed in.
        var filled = StartWith(screen).ToDictionary(pair => pair.Key, pair => pair.Text);
        return values =>
        {
            int bar = values.Int(BarKey) - 1;
            // A number that is only half typed names no bar yet.
            if (bar < 0 || bar >= staff.Bars.Count)
            {
                return [];
            }

            var boxes = FillUntouched(staff, bar, values, filled);
            boxes.AddRange(Labels(staff, bar, values, boxes));
            return boxes;
        };
    }

    // The bar numbers beside each verse box, for the words the box holds after the fill.
    private static List<(string Key, string Text)> Labels(Staff staff, int bar, ToolValues values, List<(string Key, string Text)> filledNow)
    {
        var labels = new List<(string Key, string Text)>();
        foreach (int verse in Enumerable.Range(0, LyricsText.MostVerses))
        {
            string key = TextKey(verse);
            int fresh = filledNow.FindIndex(box => box.Key == key);
            string text = fresh < 0 ? values.Text(key) : filledNow[fresh].Text;
            labels.Add((ToolField.LineLabelsKey(key), string.Join('\n', LineLabels(staff, bar, verse, text))));
        }

        return labels;
    }

    /// <summary>For each line of a verse box the bar its first syllable goes to ("bar 5"), or "" when the line finds no note.</summary>
    public static IReadOnlyList<string> LineLabels(Staff staff, int fromBar, int verse, string text)
    {
        var plan = LyricsPlan.Make(staff, fromBar, verse, LyricsText.Split(text));
        var labels = new List<string>();
        int first = 0;
        foreach (string line in text.Split('\n'))
        {
            int count = LyricsText.Split(line).Count;
            bool hasNote = count > 0 && first < plan.Placed.Count;
            labels.Add(hasNote ? string.Create(CultureInfo.InvariantCulture, $"bar {plan.Placed[first].Beat.Voice.Bar.Index + 1}") : "");
            first += count;
        }

        return labels;
    }

    private static List<(string Key, string Text)> FillUntouched(Staff staff, int bar, ToolValues values, Dictionary<string, string> filled)
    {
        var boxes = new List<(string Key, string Text)>();
        foreach (int verse in Enumerable.Range(0, LyricsText.MostVerses))
        {
            string key = TextKey(verse);
            string words = LyricsText.Read(staff, verse, bar);
            if (words != filled[key] && LyricsText.Split(values.Text(key)).SequenceEqual(LyricsText.Split(filled[key])))
            {
                filled[key] = words;
                boxes.Add((key, words));
            }
        }

        return boxes;
    }

    public static string Preview(EditorScreen screen, ToolValues values)
    {
        int bar = values.Int(BarKey) - 1;
        var staff = screen.Score.Tracks[screen.Cursor.Track].Staves[0];
        if (bar < 0 || bar >= staff.Bars.Count)
        {
            return $"There is no bar {bar + 1}.";
        }

        var parts = new List<string>();
        foreach (int verse in ChangedVerses(staff, bar, values))
        {
            var syllables = LyricsText.Split(values.Text(TextKey(verse)));
            var plan = LyricsPlan.Make(staff, bar, verse, syllables);
            if (syllables.Count > 0 && !plan.Changes(verse))
            {
                parts.Add(plan.NothingSentence(bar));
                continue;
            }

            // A skip writes nothing, so only the real syllables are counted.
            var words = plan.Placed.Where(place => place.Syllable is not null).ToList();
            parts.Add(words.Count == 0
                ? $"Takes verse {verse + 1} off from bar {bar + 1} to the end of the song."
                : WritesSentence(words.Count, verse, bar, (int)words[^1].Beat.Voice.Bar.Index));
            parts.Add(LeftOverCount(plan));
        }

        return parts.Count == 0 ? "No verse is changed." : string.Join(" ", parts.Where(part => part.Length > 0));
    }

    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        int bar = values.Int(BarKey) - 1;
        var staff = screen.Score.Tracks[screen.Cursor.Track].Staves[0];
        var changed = bar < 0 || bar >= staff.Bars.Count ? [] : ChangedVerses(staff, bar, values);
        if (changed.Count == 0)
        {
            return bar < 0 || bar >= staff.Bars.Count ? EditResult.Refused($"There is no bar {bar + 1}.") : new EditResult(true, "No verse was changed.", []);
        }

        var plans = changed.Select(verse => (Verse: verse, Plan: LyricsPlan.Make(staff, bar, verse, LyricsText.Split(values.Text(TextKey(verse)))))).ToList();
        // A verse whose words change nothing is left out, so it does not stop the others; only when no verse changes anything is the run refused.
        var writing = plans.Where(entry => entry.Plan.Changes(entry.Verse)).Select(entry => entry.Verse).ToList();
        if (writing.Count == 0)
        {
            return EditResult.Refused(string.Join(" ", plans.Select(entry => entry.Plan.NothingSentence(bar)).Distinct()));
        }

        var steps = writing.Select(verse => (IEditCommand)new SetLyricsCommand(screen.Cursor.Track, verse, bar, values.Text(TextKey(verse)))).ToList();
        var leftOver = plans.SelectMany(entry => entry.Plan.LeftOver).ToList();
        var result = screen.Apply(steps.Count == 1 ? steps[0] : new EntryCommand(steps));
        return result.Success ? result with { Message = LyricsText.LeftOverSentence(leftOver) } : result;
    }

    private static string TextKey(int verse) => TextKeyStart + (verse + 1).ToString(CultureInfo.InvariantCulture);

    private static string VerseName(int verse) => "Verse " + (verse + 1).ToString(CultureInfo.InvariantCulture);

    private static string WritesSentence(int count, int verse, int firstBar, int lastBar)
    {
        string where = lastBar == firstBar ? $"in bar {firstBar + 1}" : $"from bar {firstBar + 1} to bar {lastBar + 1}";
        return $"Writes {RollOperationSupport.Plural(count, "syllable")} of verse {verse + 1} {where}.";
    }

    /// <summary>The verses whose syllables differ from what the track has from the bar (line breaks and spacing do not count).</summary>
    private static List<int> ChangedVerses(Staff staff, int bar, ToolValues values) =>
        [.. Enumerable.Range(0, LyricsText.MostVerses).Where(verse => !LyricsText.Split(values.Text(TextKey(verse))).SequenceEqual(LyricsText.Split(LyricsText.Read(staff, verse, bar))))];

    private static string LeftOverCount(LyricsPlan plan) =>
        plan.LeftOver.Count == 0 ? "" : $"{plan.LeftOver.Count.ToString(CultureInfo.InvariantCulture)} {(plan.LeftOver.Count == 1 ? "syllable is" : "syllables are")} left over: no note is left for {(plan.LeftOver.Count == 1 ? "it" : "them")}.";
}
