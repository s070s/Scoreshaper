using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using System.Globalization;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of Apply a technique over a range: let ring or palm mute, on or off (no strength), for the notes of the cursor's track that are on the
/// chosen strings in the chosen bars. It builds the notes of that range and hands them to <see cref="RollTechniqueCommand"/>, so it is one undo step, a Guitar Pro
/// save keeps the marks, and a beat that cannot take the technique is skipped and named. Turning it off also takes the mark off a beat that carries it for all its notes.
/// </summary>
public static class TechniqueRangeTool
{
    /// <summary>The group of the tool in the Tools menus (with the strings tools, since it works on chosen strings).</summary>
    public const string Group = TuningTool.Group;

    private const string TechniqueKey = "technique";
    private const string StateKey = "state";
    private const string FirstBarKey = "firstBar";
    private const string LastBarKey = "lastBar";
    private const string HighestStringKey = "highestString";
    private const string LowestStringKey = "lowestString";
    private const string PalmMuteChoice = "Palm mute";
    private const string LetRingChoice = "Let ring";
    private const string OnChoice = "On";
    private const string OffChoice = "Off";
    private const int MostBars = 9999;
    private const int MostStrings = Tunings.HighestStringNumber;

    /// <summary>The settings: the technique, on or off, the bars and the strings (1 is the highest string, as Guitar Pro numbers them).</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(TechniqueKey, "Technique", PalmMuteChoice, PalmMuteChoice, LetRingChoice).WithKeys("palm-mute", "let-ring"),
        ToolField.Choice(StateKey, "Turn it", OnChoice, OnChoice, OffChoice).WithKeys("on", "off").Explained("Only on or off; palm mute has no strength."),
        ToolField.Number(FirstBarKey, "From bar", 1, 1, MostBars),
        ToolField.Number(LastBarKey, "To bar", 1, 1, MostBars),
        ToolField.Number(HighestStringKey, "Highest string to use", 1, 1, MostStrings).Explained("String 1 is the highest string."),
        ToolField.Number(LowestStringKey, "Lowest string to use", MostStrings, 1, MostStrings),
    ];

    /// <summary>The window opens on the selected bars (else the cursor's bar to the end of the song) and on every string of the cursor's track, never on what was typed last.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [FirstBarKey, LastBarKey, HighestStringKey, LowestStringKey];

    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen)
    {
        var bars = screen.Selection.Items.Select(item => item.Position.Bar).ToList();
        int first = bars.Count > 0 ? bars.Min() : screen.Cursor.BarInSong;
        int last = bars.Count > 0 ? bars.Max() : screen.Score.MasterBars.Count - 1;
        int stringCount = StringsOf(screen).Select(staff => staff.Tuning.Count).DefaultIfEmpty(MostStrings).Max();
        return
        [
            (FirstBarKey, Text(first + 1)),
            (LastBarKey, Text(last + 1)),
            (LowestStringKey, Text(stringCount)),
        ];
    }

    /// <summary>Sets or clears the technique in the range, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        int highest = values.Int(HighestStringKey);
        int lowest = values.Int(LowestStringKey);
        int firstBar = values.Int(FirstBarKey) - 1;
        int lastBar = Math.Min(values.Int(LastBarKey), screen.Score.MasterBars.Count) - 1;
        if (highest > lowest)
        {
            return EditResult.Refused("The highest string must have a lower number than the lowest string (string 1 is the highest).");
        }

        if (firstBar > lastBar)
        {
            return EditResult.Refused(firstBar >= screen.Score.MasterBars.Count ? $"The song has only {Counts.Of(screen.Score.MasterBars.Count, "bar")}." : "The first bar must not be after the last bar.");
        }

        if (StringsOf(screen).Count == 0)
        {
            return EditResult.Refused("This track has no strings.");
        }

        var items = ItemsIn(screen, firstBar, lastBar, highest, lowest);
        if (items.Count == 0)
        {
            return EditResult.Refused("There are no notes on those strings in those bars.");
        }

        var technique = values.Text(TechniqueKey) == LetRingChoice ? RollTechnique.LetRing : RollTechnique.PalmMute;
        return screen.Apply(new RollTechniqueCommand(items, technique, values.Text(StateKey) == OnChoice));
    }

    /// <summary>The sentence under the settings: how many notes the range holds.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        int lastBar = Math.Min(values.Int(LastBarKey), screen.Score.MasterBars.Count) - 1;
        if (values.Int(HighestStringKey) > values.Int(LowestStringKey) || values.Int(FirstBarKey) - 1 > lastBar || StringsOf(screen).Count == 0)
        {
            return "Choose bars and strings that hold notes.";
        }

        int count = ItemsIn(screen, values.Int(FirstBarKey) - 1, lastBar, values.Int(HighestStringKey), values.Int(LowestStringKey)).Count;
        string state = values.Text(StateKey) == OnChoice ? "on" : "off";
        return $"{Counts.Of(count, "note", "gets", "get")} {values.Text(TechniqueKey).ToLowerInvariant()} {state}.";
    }

    /// <summary>The stringed staves of the cursor's track.</summary>
    private static List<Staff> StringsOf(EditorScreen screen) => [.. screen.Score.Tracks[screen.ActiveTrack].Staves.Where(staff => staff.IsStringed)];

    /// <summary>Every note of the cursor's track in the bars (0-based, both ends included) on the strings (Guitar Pro numbers), in every voice.</summary>
    private static List<SelectedItem> ItemsIn(EditorScreen screen, int firstBar, int lastBar, int highestString, int lowestString)
    {
        var items = new List<SelectedItem>();
        foreach (var staff in StringsOf(screen))
        {
            foreach (var bar in staff.Bars.Skip(firstBar).Take(lastBar - firstBar + 1))
            {
                var notes = bar.Voices.SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes);
                items.AddRange(notes
                    .Where(note => StaffPitch.Label(staff, (int)note.String) >= highestString && StaffPitch.Label(staff, (int)note.String) <= lowestString)
                    .Select(note => new SelectedItem(BeatPosition.Of(note.Beat), Selection.NoteKey(note))));
            }
        }

        return items;
    }

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}
