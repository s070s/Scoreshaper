using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Refret tool: the selected notes keep their pitch and move to other strings and frets inside a string range and a fret
/// area (<see cref="RefretCommand"/>). The defaults allow every string and every fret, so a run with no change only lets TabPlanner pick the places again.
/// </summary>
public static class RefretTool
{
    /// <summary>The group of the tool in the Tools menus (it sits with the tuning tools).</summary>
    public const string Group = TuningTool.Group;

    private const string HighestStringKey = "highestString";
    private const string LowestStringKey = "lowestString";
    private const string LowestFretKey = "lowestFret";
    private const string HighestFretKey = "highestFret";
    private const int FirstString = 1;

    internal const string WithoutStrings = "These notes are on a track without strings.";

    /// <summary>The settings of the Refret dialog: the strings (1 is the highest, as Guitar Pro numbers them) and frets the notes may use.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(HighestStringKey, "Highest string to use", FirstString, FirstString, Tunings.HighestStringNumber).Explained("String 1 is the highest string."),
        ToolField.Number(LowestStringKey, "Lowest string to use", Tunings.HighestStringNumber, FirstString, Tunings.HighestStringNumber),
        ToolField.Number(LowestFretKey, "Lowest fret", 0, 0, MusicLimits.HighestFret),
        ToolField.Number(HighestFretKey, "Highest fret", MusicLimits.HighestFret, 0, MusicLimits.HighestFret).Explained("A beat moves only when all its selected notes fit; else its notes stay and the message says how many."),
    ];

    /// <summary>The window opens on every string of the cursor's track, never on the strings typed last.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [HighestStringKey, LowestStringKey];

    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen)
    {
        var staves = screen.Score.Tracks[screen.Cursor.Track].Staves.Where(staff => staff.IsStringed);
        int stringCount = staves.Select(staff => staff.Tuning.Count).DefaultIfEmpty(Tunings.HighestStringNumber).Max();
        return
        [
            (HighestStringKey, FirstString.ToString(CultureInfo.InvariantCulture)),
            (LowestStringKey, stringCount.ToString(CultureInfo.InvariantCulture)),
        ];
    }

    /// <summary>Refrets the selected notes, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        screen.Apply(new RefretCommand(screen.Selection.Items, values.Int(HighestStringKey), values.Int(LowestStringKey), values.Int(LowestFretKey), values.Int(HighestFretKey)));

    /// <summary>The sentence under the settings: the range and area the notes may use.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        if (screen.Selection.Items.Count == 0)
        {
            return "Select the notes to refret first.";
        }

        var notesByBeat = new Dictionary<Beat, List<Note>>();
        bool hasNotes = MovePlanner.CollectNotes(screen.Score, screen.Selection.Items, notesByBeat).Length == 0;
        if (hasNotes && IsWithoutStrings(notesByBeat.Keys))
        {
            return WithoutStrings;
        }

        return $"The notes keep their pitch and use strings {values.Int(HighestStringKey)} to {values.Int(LowestStringKey)}, frets {values.Int(LowestFretKey)} to {values.Int(HighestFretKey)}.";
    }

    /// <summary>Whether every one of the beats is on a track without strings, so no setting of the tool can move a note.</summary>
    internal static bool IsWithoutStrings(IEnumerable<Beat> beats) => beats.All(beat => !beat.Voice.Bar.Staff.IsStringed);
}
