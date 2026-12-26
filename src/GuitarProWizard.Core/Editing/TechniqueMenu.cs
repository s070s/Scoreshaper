namespace GuitarProWizard.Core.Editing;

/// <summary>One group of the Technique submenu: its title and the ids of the registered tools that are its lines, in order. A group is on for guitar tracks only, for drum tracks only (<paramref name="IsForDrums"/>), or for both (<paramref name="IsOnDrumsToo"/>).</summary>
public sealed record TechniqueGroup(string Title, IReadOnlyList<string> ToolIds, bool IsForDrums = false, bool IsOnDrumsToo = false);

/// <summary>
/// The Technique submenu of the Note menu and of the right-click menu: groups of lines that are registered tools (so each line is also found by
/// Find a tool). To add a line, add the tool's id to its group below (a tool is registered in <see cref="EditorTools"/>). A tool that is not
/// registered in the registry in use leaves its line out, so a group with no tool is not shown.
/// </summary>
public static class TechniqueMenu
{
    public const string Title = "Technique";

    /// <summary>The groups, in menu order. The drum group is on only for a drum track; every other group is off there.</summary>
    public static readonly IReadOnlyList<TechniqueGroup> Groups =
    [
        new("Pitch", ["guitar-bend", GuitarBendTool.ShapeInRollId, "bend-vibrato", "bend-ramp", "hammer-pull-off", "roll-slide", "vibrato-mark", RollCurveTools.VibratoSettingsId, "whammy-bar"]),
        new("Slides", ["slide-shift", "slide-legato", "slide-in-from-below", "slide-in-from-above", "slide-out-down", "slide-out-up", "slide-none"]),
        new("Right hand", ["roll-tapping", "tremolo-picking-last", "slap-and-pop", "pick-stroke", "strum", "golpe", "rasgueado"]),
        new("Touch", ["palm-mute", "let-ring", "dead-note", "ghost-note", "natural-harmonic", "other-harmonics", "harmonic", "wah-pedal"]),
        new("Accents", ["accent-mark", "heavy-accent-mark", "staccato-mark", "tenuto-mark"], IsOnDrumsToo: true),
        new("Grace notes", ["grace-notes"], IsOnDrumsToo: true),
        new("Loudness", ["dynamic", "crescendo", "diminuendo"], IsOnDrumsToo: true),
        new("Marks", ["slur", "fermata", "octave-8va", "octave-15ma", "show-accidental", "stem-auto", "stem-up", "stem-down", "beam-break", "beam-reset"], IsOnDrumsToo: true),
        new("Fingering", ["fingering", "barre-line", "string-number"]),
        new("Drums", ["flam", "drum-roll", "hi-hat-state", "rim-shot"], IsForDrums: true),
    ];

    // Lines that change no note (Vibrato settings keeps its choices) are not in the cursor rule; two tools outside the menu are.
    private static readonly string[] OtherToolsOfTheCursor = ["clear-techniques", "other-tuplet"];

    // The marks of a beat also go on a rest.
    private static readonly string[] MarksOfARest = ["dynamic", "fermata", "wah-pedal", "golpe", "rasgueado", "whammy-bar"];

    // Ghost note marks a drum hit too, though the rest of its group does not suit drums.
    private static readonly string[] ToolsForDrumsToo = ["ghost-note"];

    /// <summary>Whether the tool works on the note under the cursor when nothing is selected.</summary>
    public static bool WorksOnTheCursorsNote(string toolId) =>
        OtherToolsOfTheCursor.Contains(toolId) || (toolId != RollCurveTools.VibratoSettingsId && Groups.Any(group => group.ToolIds.Contains(toolId)));

    /// <summary>Whether such a tool also takes a rest under the cursor.</summary>
    public static bool TakesARest(string toolId) => MarksOfARest.Contains(toolId);

    /// <summary>Whether the cursor stands on a note or on a rest of the chosen voice.</summary>
    public static bool HasItemUnderCursor(EditorCursor cursor) =>
        cursor.EditBeat is { } beat && (beat.Notes.Count == 0 || cursor.MatchingNote is not null);

    /// <summary>The groups that have at least one tool in the registry, each with its tools in order.</summary>
    public static IEnumerable<(TechniqueGroup Group, IReadOnlyList<EditorTool> Tools)> GroupsIn(ToolRegistry registry) =>
        Groups
            .Select(group => (Group: group, Tools: (IReadOnlyList<EditorTool>)group.ToolIds.Select(registry.ForId).OfType<EditorTool>().ToList()))
            .Where(found => found.Tools.Count > 0);

    /// <summary>
    /// A technique line is on for a drum track only when it is a drum line (or its group is on for drums too), and a drum line only on a drum track; any
    /// other tool is not affected.
    /// </summary>
    public static bool IsOnForTrack(EditorTool tool, bool isDrumTrack) =>
        ToolsForDrumsToo.Contains(tool.Id)
        || Groups.FirstOrDefault(group => group.ToolIds.Contains(tool.Id)) is not { } found || found.IsOnDrumsToo || found.IsForDrums == isDrumTrack;
}
