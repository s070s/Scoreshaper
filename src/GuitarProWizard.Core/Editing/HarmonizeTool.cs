using AlphaTab.Model;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Harmonize tool: each selected note gets a diatonic third, fourth, fifth, sixth or octave above or below it,
/// or the triad or seventh chord built on it (<see cref="HarmonizeCommand"/>). The scale is chosen as in <see cref="ScaleRemapTool"/> (the song's key
/// to start with); a beat that is already a chord is left as it is or rebuilt from its highest note.
/// </summary>
public static class HarmonizeTool
{
    private const string AddKey = "add";
    private const string DirectionKey = "direction";
    private const string ChordsKey = "chords";
    private const string ScaleKey = "scale";
    private const string RootKey = "root";
    private const string CustomKey = "custom";
    private const string OutsideKey = "outside";
    private const string AboveChoice = "Above";
    private const string BelowChoice = "Below";
    private const string LeaveChoice = "Leave them";
    private const string RebuildChoice = "Rebuild them";

    private static readonly (string Words, HarmonyKind Kind, string Phrase)[] Additions =
    [
        ("Third", HarmonyKind.Third, "a third"),
        ("Fourth", HarmonyKind.Fourth, "a fourth"),
        ("Fifth", HarmonyKind.Fifth, "a fifth"),
        ("Sixth", HarmonyKind.Sixth, "a sixth"),
        ("Octave", HarmonyKind.Octave, "an octave"),
        ("Triad", HarmonyKind.Triad, "a triad"),
        ("Seventh chord", HarmonyKind.Seventh, "a seventh chord"),
    ];

    /// <summary>A triad or seventh chord is built up from the note in the scale, so it has no Interval goes setting.</summary>
    private static bool IsChord(string words) => Additions.Any(addition => addition.Words == words && addition.Kind is HarmonyKind.Triad or HarmonyKind.Seventh);

    /// <summary>The settings of the Harmonize tool dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(AddKey, "Add", Additions[0].Words, [.. Additions.Select(addition => addition.Words)]).WithKeys("third", "fourth", "fifth", "sixth", "octave", "triad", "seventh-chord"),
        ToolField.Choice(DirectionKey, "Interval goes", AboveChoice, AboveChoice, BelowChoice).WithKeys("above", "below").ShownOnlyWhen(values => !IsChord(values.Text(AddKey))),
        ToolField.Choice(ChordsKey, "Beats that are chords already", LeaveChoice, LeaveChoice, RebuildChoice).WithKeys("leave", "rebuild"),
        ToolField.Choice(ScaleKey, "Scale", ScaleRemapTool.SongKeyChoice, ScaleRemapTool.ScaleNames).NamesAreData(),
        ToolField.Choice(RootKey, "Root note", ScaleRemapTool.SongKeyChoice, ScaleRemapTool.RootChoices).WithKeys(ScaleRemapTool.RootKeys),
        ToolField.NoteSet(CustomKey, "Custom notes", ScaleRemapTool.MajorScaleMask).Explained(ScaleRemapTool.CustomNotesHint).ShownOnlyWhen(ScaleKey, ScaleTable.CustomName),
        ToolField.Choice(OutsideKey, "Notes outside the scale first go", nameof(OutsideDirection.Up), nameof(OutsideDirection.Up), nameof(OutsideDirection.Down)).WithKeys("up", "down"),
        FollowMaps.Field(MapKinds.Scale),
    ];

    /// <summary>Harmonizes the selected notes with the dialog settings, as one undo step. A success message names the beats that were skipped and the chords that were left.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        var (kind, above, rebuild, scales, outside) = Read(screen, values);
        return screen.Apply(new HarmonizeCommand(screen.Selection.Items, scales, kind, above, outside, rebuild));
    }

    /// <summary>The sentence under the settings: how many beats get the harmony, how many chords are left and which beats cannot take it.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        var (kind, above, rebuild, scales, outside) = Read(screen, values);
        var (problem, harmonized, left, skipped) = new HarmonizeCommand(screen.Selection.Items, scales, kind, above, outside, rebuild).Preview(screen.Score);
        if (problem.Length > 0)
        {
            return problem;
        }

        string phrase = Additions.First(addition => addition.Kind == kind).Phrase;
        bool isDyad = kind is not (HarmonyKind.Triad or HarmonyKind.Seventh);
        string direction = isDyad ? (above ? " above" : " below") : "";
        string leftText = left > 0 ? $", {left} {(left == 1 ? "chord is" : "chords are")} left as {(left == 1 ? "it is" : "they are")}" : "";
        // Several keys can fit the notes, so the sentence says which one "Song key" stands for.
        bool followsMap = FollowMaps.Read(values).HasFlag(MapKinds.Scale) && SongMapCache.Of(screen.History, screen.Score).Scales.Count > 0;
        bool namesKey = harmonized > 0 && !followsMap && values.Text(RootKey) == ScaleRemapTool.SongKeyChoice;
        var bars = ScaleRemapTool.TouchedBars(screen);
        string keyText = namesKey ? $" in {DiatonicStep.KeyOfSong(screen.Score, bars).Text}" : followsMap ? " in the scales of the song map" : "";
        string sentence = $"{harmonized} {(harmonized == 1 ? "beat gets" : "beats get")} {phrase}{direction}{keyText}{leftText}.";
        string keyChange = namesKey ? KeyChangeSentence(screen.Score, bars) : "";
        return string.Join(" ", new[] { sentence, skipped, keyChange }.Where(part => part.Length > 0));
    }

    /// <summary>Where the key signature changes inside the touched bars, or "" when they all have one.</summary>
    private static string KeyChangeSentence(Score score, List<int> bars)
    {
        var inOrder = bars.Order().ToList();
        var changed = inOrder.Where(bar => score.MasterBars[bar].KeySignature != score.MasterBars[inOrder[0]].KeySignature).ToList();
        return changed.Count == 0 ? "" : $"The key changes in bar {changed[0] + 1}. For the key of each part, select the bars before and after it on their own.";
    }

    private static (HarmonyKind Kind, bool Above, bool Rebuild, NoteScales Scales, OutsideDirection Outside) Read(EditorScreen screen, ToolValues values)
    {
        var kind = Array.Find(Additions, addition => addition.Words == values.Text(AddKey)).Kind;
        return (kind, values.Text(DirectionKey) == AboveChoice, values.Text(ChordsKey) == RebuildChoice,
            ScaleRemapTool.ReadScales(screen, values, ScaleKey, RootKey, CustomKey), Enum.Parse<OutsideDirection>(values.Text(OutsideKey)));
    }
}
