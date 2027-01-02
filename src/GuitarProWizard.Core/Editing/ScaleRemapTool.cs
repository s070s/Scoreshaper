using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Remap to scale tool: the selected notes move from one scale to another (<see cref="ScaleRemap"/>,
/// <see cref="RemapScaleCommand"/>). A scale is a name from the scale table, or Custom (a number from 1 to 4095 whose bit n is on when
/// the note n semitones above the root belongs to the scale: 2741 is the major scale). A root is a note name, or the song's key (the
/// key the notes suggest, on its minor root when the song is written in that minor key, <see cref="DiatonicStep.SongRoot"/>), which
/// both roots start on. The scale "Song key" is the scale of that key (<see cref="DiatonicStep.SongScaleOf"/>) and is every scale row's start.
/// </summary>
public static class ScaleRemapTool
{
    internal const string SongKeyChoice = "Song key";
    private const string SourceScaleKey = "sourceScale";
    private const string SourceRootKey = "sourceRoot";
    private const string SourceCustomKey = "sourceCustom";
    private const string TargetScaleKey = "targetScale";
    private const string TargetRootKey = "targetRoot";
    private const string TargetCustomKey = "targetCustom";
    private const string RuleKey = "rule";
    private const string MatchKey = "match";
    internal const int MajorScaleMask = 2741;

    /// <summary>The hint of every row of note buttons for a custom scale.</summary>
    internal const string CustomNotesHint = "Press the notes of the scale; 1 is the root.";
    private const int NotesPerOctave = 12;

    /// <summary>The scale choices: "Song key" first (the song's own scale, major or natural minor), then the scales, then Custom.</summary>
    internal static readonly IReadOnlyList<string> ScaleNames = ScaleCatalog.Listed([SongKeyChoice], [ScaleTable.CustomName]);
    /// <summary>The words of the "Match notes by" choices, in the order of <see cref="NoteMatch"/>.</summary>
    private static readonly string[] MatchNames = ["Automatic", "Step by step", "Nearest note"];

    internal static readonly string[] RootChoices = [SongKeyChoice, .. Enumerable.Range(0, NotesPerOctave).Select(KeyNames.PitchClassNameBothWays)];

    /// <summary>The fixed keys of <see cref="RootChoices"/> a settings file keeps: the song's key, then the pitch classes counted from C.</summary>
    internal static readonly string[] RootKeys = ["song", .. Enumerable.Range(0, NotesPerOctave).Select(root => $"pitch-class-{root}")];

    /// <summary>The settings of the Remap to scale tool dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(SourceScaleKey, "From scale", SongKeyChoice, ScaleNames).NamesAreData(),
        ToolField.Choice(SourceRootKey, "From root note", SongKeyChoice, RootChoices).WithKeys(RootKeys),
        ToolField.NoteSet(SourceCustomKey, "From custom notes", MajorScaleMask).Explained(CustomNotesHint).ShownOnlyWhen(SourceScaleKey, ScaleTable.CustomName),
        ToolField.Choice(TargetScaleKey, "To scale", "Natural Minor", ScaleNames).NamesAreData(),
        ToolField.Choice(TargetRootKey, "To root note", SongKeyChoice, RootChoices).WithKeys(RootKeys),
        ToolField.NoteSet(TargetCustomKey, "To custom notes", MajorScaleMask).Explained(CustomNotesHint).ShownOnlyWhen(TargetScaleKey, ScaleTable.CustomName),
        ToolField.Choice(RuleKey, "Notes outside the scale", nameof(OutOfScaleRule.Nearest), nameof(OutOfScaleRule.Nearest), nameof(OutOfScaleRule.Keep)).WithKeys("nearest", "keep"),
        ToolField.Choice(MatchKey, "Match notes by", MatchNames[0], MatchNames).WithKeys("automatic", "step-by-step", "nearest-note"),
        FollowMaps.Field(MapKinds.Scale).Explained("To scale is the scale of the song map at each note. Where the map says nothing, the settings of this window count."),
    ];

    /// <summary>Remaps the selected notes with the dialog settings, as one undo step. A success message names the beats that were skipped.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        var (source, target, rule, match) = Read(screen, values);
        return screen.Apply(new RemapScaleCommand(screen.Selection.Items, source, target, rule, match));
    }

    /// <summary>The sentence under the settings: how many selected notes change pitch and which beats cannot take it.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        var (source, target, rule, match) = Read(screen, values);
        return new RemapScaleCommand(screen.Selection.Items, source, target, rule, match).Preview(screen.Score).ChangingSentence();
    }

    private static (ScaleChoice Source, NoteScales Target, OutOfScaleRule Rule, NoteMatch Match) Read(EditorScreen screen, ToolValues values)
    {
        var source = ReadChoice(screen, values, SourceScaleKey, SourceRootKey, SourceCustomKey);
        var target = ReadScales(screen, values, TargetScaleKey, TargetRootKey, TargetCustomKey);
        var match = (NoteMatch)Math.Max(0, Array.IndexOf(MatchNames, values.Text(MatchKey)));
        return (source, target, Enum.Parse<OutOfScaleRule>(values.Text(RuleKey)), match);
    }

    internal static ScaleChoice ReadChoice(EditorScreen screen, ToolValues values, string scaleKey, string rootKey, string customKey)
    {
        var bars = TouchedBars(screen);
        return ReadChoice(values, scaleKey, rootKey, customKey, DiatonicStep.SongRoot(screen.Score, bars), DiatonicStep.SongScaleOf(screen.Score, bars).Scale.Name);
    }

    /// <summary>The scale of each note: the one of the song map where the tool follows it, else the one the values name.</summary>
    internal static NoteScales ReadScales(EditorScreen screen, ToolValues values, string scaleKey, string rootKey, string customKey) =>
        HarmonySource.Of(screen, values, ReadChoice(screen, values, scaleKey, rootKey, customKey)).Scales;

    /// <summary>The bars (counted from 0) whose key "Song key" means: those the selection touches, else the cursor's bar.</summary>
    internal static List<int> TouchedBars(EditorScreen screen) => [.. ChordNameTool.Positions(screen).Select(position => position.Bar).Distinct()];

    /// <summary>
    /// The scale and root the values name; <paramref name="songRoot"/> is the root "Song key" stands for and <paramref name="songScaleName"/> the
    /// scale it stands for (major, or natural minor in a minor song).
    /// </summary>
    internal static ScaleChoice ReadChoice(ToolValues values, string scaleKey, string rootKey, string customKey, int songRoot, string songScaleName = "Major")
    {
        string name = values.Text(scaleKey);
        if (name == SongKeyChoice)
        {
            name = songScaleName;
        }

        var scale = name == ScaleTable.CustomName && ScaleTable.TryCustom(values.Int(customKey), out var custom) ? custom : ScaleCatalog.Find(name);
        string rootText = values.Text(rootKey);
        int root = rootText == SongKeyChoice ? songRoot : Array.IndexOf(RootChoices, rootText) - 1;
        return new ScaleChoice(scale ?? ScaleTable.All[0], root);
    }
}
