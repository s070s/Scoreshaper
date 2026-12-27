namespace GuitarProWizard.Core.Editing;

/// <summary>One row of "Find a tool": the menu line it runs (as the menu bar runs it), its words, group (a tool's group, else the menu), live key, and whether it can run now (else why not).</summary>
public sealed record FoundItem(MenuBarItem Line, string Label, string Group, string KeyText, bool IsEnabled, string OffReason)
{
    /// <summary>
    /// What a screen reader says for the row (its list item takes this text as its name): "Undo, Edit, Ctrl+Z", and for a line that cannot run now
    /// "Check song…, Check, off: This song has no notes to check."
    /// </summary>
    public override string ToString()
    {
        var parts = new List<string> { Label, Group, KeyText };
        if (!IsEnabled && OffReason.Length > 0)
        {
            parts.Add($"off: {OffReason}");
        }

        return string.Join(", ", parts.Where(part => part.Length > 0));
    }
}

/// <summary>
/// "Find a tool" (Ctrl+Q): the tools whose name, group or key words hold every typed word, best first. A tool whose name starts
/// with the text comes first, then names whose words start with the typed words, then names that hold them anywhere, then tools
/// found only by their group, their key words or their everyday words (those that hold the text in one piece first). Within a rank
/// the tools keep the order of the Tools menu.
/// </summary>
public static class ToolSearch
{
    /// <summary>The sentence of an empty list, under the box and for a screen reader.</summary>
    public const string NothingFound = "No tool or menu line fits these words.";

    /// <summary>What a screen reader says when the choice moves: the row, why it cannot run, and its place ("Undo, Edit, Ctrl+Z, 2 of 7").</summary>
    public static string SpokenChoice(IList<FoundItem> found, FoundItem? chosen)
    {
        if (found.Count == 0)
        {
            return NothingFound;
        }

        return chosen is null ? "" : $"{chosen.ToString().TrimEnd('.')}, {found.IndexOf(chosen) + 1} of {found.Count}";
    }

    private const int NameStartsWithText = 0;
    private const int NameWordsStart = 1;
    private const int NameHoldsWords = 2;
    // Among the lines found by group or key words: the typed text in one piece goes before words that stand apart, and what was found before the
    // everyday words were added goes before what only they find.
    private const int TextInKeyWords = 3;
    private const int TextInSearchWords = 4;
    private const int FoundElsewhere = 5;
    private const int FoundBySearchWords = 6;

    // Everyday words for a tool or a menu line, by its name without the ellipsis. They are only searched, never shown.
    private static readonly Dictionary<string, string> SearchWords = BuildSearchWords();

    private static Dictionary<string, string> BuildSearchWords()
    {
        const string AddBar = "add bar, new bar, measure";
        const string RemoveBar = "remove bar, measure";
        const string Meter = "measure, meter";
        const string Steps = "half step, whole step";
        const string Swing = "shuffle, triplet feel";
        const string PlainText = "plain text TXT";
        var words = new Dictionary<string, string>
        {
            ["Export"] = "PDF PNG picture image sheet Guitar Pro MIDI file",
            ["Export as audio"] = "WAV sound file",
            ["Export as text tab"] = PlainText,
            ["Copy as text tab"] = PlainText,
            ["Export as MusicXML"] = "MuseScore Sibelius Finale XML",
            ["Parts"] = "show hide tracks",
            ["Full screen"] = "fullscreen",
            ["Add audio file"] = "backing track recording MP3 WAV FLAC",
            ["Zoom in"] = "bigger larger enlarge",
            ["Zoom out"] = "smaller",
            ["Decrease velocity"] = "quieter softer",
            ["Change velocity"] = "volume of the notes",
            ["Insert bar before"] = AddBar,
            ["Insert bar after"] = AddBar,
            ["Insert bars"] = AddBar,
            ["Delete bar"] = RemoveBar,
            ["Delete bars"] = RemoveBar,
            ["Duplicate track"] = "copy track",
            ["Chord box"] = "chord diagram",
            ["Tuning"] = "retune, drop D, half step down",
            ["Time signature"] = Meter,
            ["Bar time signature"] = Meter,
            ["Transpose"] = Steps,
            ["Bend"] = Steps,
            ["Apply swing"] = Swing,
            ["Groove and swing"] = Swing,
            ["Chord to strum"] = "strumming",
            ["Chord builder"] = "power chord",
            ["Pickup bar"] = "anacrusis, upbeat",
            ["Move to track"] = "copy to track, copy to another track",
            ["Sound"] = "change instrument",
            ["Lyrics"] = "words, sing",
        };
        // The lines of the Colour submenu are found by its title.
        foreach (string colour in TrackColours.Names.Append(EditorMenuBar.NoColourLine))
        {
            words[colour] = EditorMenuBar.ColourLine;
        }

        return words;
    }

    private static readonly char[] WordBreaks = [' ', '-', '/', '(', ')', '.', ','];

    /// <summary>The tools that match the text, best first; every tool, in menu order, when the text is empty.</summary>
    public static IReadOnlyList<EditorTool> Find(ToolRegistry tools, string text)
    {
        string query = Clean(text);
        if (query.Length == 0)
        {
            return tools.All;
        }

        var queryWords = WordsOf(query);
        return tools.All
            .Select((tool, index) => (Tool: tool, Index: index, Rank: RankOf(tool, query, queryWords)))
            .Where(found => found.Rank is not null)
            .OrderBy(found => found.Rank)
            .ThenBy(found => found.Index)
            .Select(found => found.Tool)
            .ToList();
    }

    /// <summary>How many used items are remembered for the ranking.</summary>
    public const int MostRecentKept = 10;

    /// <summary>
    /// What "Find a tool" lists for the text: the tools, then every other line of the menu bar (an action with a menu line, with its live key), best first.
    /// A tool and its menu line are one row. Ranks are those of <see cref="Find"/>; within a rank the items used lately (<paramref name="recent"/>, the
    /// ids of <see cref="IdOf"/>, latest first) come first, then the menu order. An item that cannot run now is in the list with its reason.
    /// </summary>
    public static IReadOnlyList<FoundItem> FindItems(ToolRegistry tools, string text, EditorMenuState state, IReadOnlyList<string> recent)
    {
        string query = Clean(text);
        var queryWords = WordsOf(query);
        return ItemsOf(tools)
            .Select((candidate, index) => (Candidate: candidate, Index: index, Rank: query.Length == 0 ? 0 : RankOf(candidate.Label, candidate.Group, candidate.KeyWords, SearchWordsOf(candidate.Label), query, queryWords)))
            .Where(found => found.Rank is not null)
            .OrderBy(found => found.Rank)
            .ThenBy(found => RecentPlace(recent, IdOf(found.Candidate.Line)))
            .ThenBy(found => found.Index)
            .Select(found => ToFound(found.Candidate, state))
            .ToList();
    }

    /// <summary>The id that stands for a line in the recent list: its key action, else its setting, voice, app action or track line.</summary>
    public static string IdOf(MenuBarItem line) =>
        line.Action is { } action ? action.ToString()
        : line.Setting != MenuSetting.None ? line.Setting.ToString()
        : line.Voice > 0 ? $"Voice{line.Voice}"
        : line.App is { } app ? app.ToString()
        : line.TrackLine;

    private static int RecentPlace(IReadOnlyList<string> recent, string id)
    {
        for (int place = 0; place < recent.Count; place++)
        {
            if (recent[place] == id)
            {
                return place;
            }
        }

        return int.MaxValue;
    }

    private static FoundItem ToFound(Candidate candidate, EditorMenuState state)
    {
        var line = candidate.Line;
        bool isEnabled = candidate.Tool is { } tool ? EditorMenuBar.IsToolEnabled(tool, state) : EditorMenuBar.IsEnabled(line, state);
        return new FoundItem(line, candidate.Tool is null ? line.Label : candidate.Tool.MenuLabel, candidate.Group, line.KeyText, isEnabled, isEnabled ? "" : EditorMenuBar.OffReason(line, state));
    }

    /// <summary>Every tool of the registry, then every line of the menu bar that is not a tool's (once per action; the Find a tool line itself and the Part list are left out).</summary>
    private static List<Candidate> ItemsOf(ToolRegistry tools)
    {
        var items = tools.All.Select(tool => new Candidate(tool.Label, tool.Group, tool.Key.Words, new MenuBarItem(tool.MenuLabel, tool.Action), tool)).ToList();
        var seen = new HashSet<string>(items.Select(item => IdOf(item.Line)));
        foreach (var menu in EditorMenuBar.WithTools(tools))
        {
            foreach (var line in menu.Lines)
            {
                bool isLeftOut = line.Action == EditorAction.FindTool || line.Setting == MenuSetting.PartChoice;
                if (!isLeftOut && seen.Add(IdOf(line)))
                {
                    string keyWords = line.Action is { } action ? EditorKeys.All.FirstOrDefault(row => row.Action == action)?.Words ?? "" : "";
                    items.Add(new Candidate(line.Label, menu.Title, keyWords, line, null));
                }
            }
        }

        return items;
    }

    private sealed record Candidate(string Label, string Group, string KeyWords, MenuBarItem Line, EditorTool? Tool);

    /// <summary>The rank of a tool for the text (lower is better), or null when one of the typed words is nowhere in it.</summary>
    private static int? RankOf(EditorTool tool, string query, IReadOnlyList<string> queryWords) =>
        RankOf(tool.Label, tool.Group, tool.Key.Words, "", query, queryWords);

    private static string SearchWordsOf(string label) => SearchWords.GetValueOrDefault(label.TrimEnd('…'), "");

    private static int? RankOf(string label, string group, string keyWords, string searchWords, string query, IReadOnlyList<string> queryWords)
    {
        string name = Clean(label);
        if (name.StartsWith(query, StringComparison.Ordinal))
        {
            return NameStartsWithText;
        }

        var nameWords = WordsOf(name);
        if (queryWords.All(word => nameWords.Any(nameWord => nameWord.StartsWith(word, StringComparison.Ordinal))))
        {
            return NameWordsStart;
        }

        if (queryWords.All(word => name.Contains(word, StringComparison.Ordinal)))
        {
            return NameHoldsWords;
        }

        if (Clean(group).Contains(query, StringComparison.Ordinal) || Clean(keyWords).Contains(query, StringComparison.Ordinal))
        {
            return TextInKeyWords;
        }

        if (Clean(searchWords).Contains(query, StringComparison.Ordinal))
        {
            return TextInSearchWords;
        }

        string everything = string.Join(' ', name, Clean(group), Clean(keyWords));
        if (queryWords.All(word => everything.Contains(word, StringComparison.Ordinal)))
        {
            return FoundElsewhere;
        }

        string withSearchWords = $"{everything} {Clean(searchWords)}";
        return queryWords.All(word => withSearchWords.Contains(word, StringComparison.Ordinal)) ? FoundBySearchWords : null;
    }

    /// <summary>Lower case, no "..." and no spaces at the ends: "Transpose diatonically..." and "transpose diatonically" are the same.</summary>
    private static string Clean(string text) => text.Replace("...", "", StringComparison.Ordinal).Replace('…', ' ').Trim().ToLowerInvariant();

    private static List<string> WordsOf(string text) => [.. text.Split(WordBreaks, StringSplitOptions.RemoveEmptyEntries)];
}
