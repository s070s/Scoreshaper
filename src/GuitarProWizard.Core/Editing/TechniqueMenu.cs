namespace GuitarProWizard.Core.Editing;

/// <summary>One group of the Technique submenu: its title and the ids of the registered tools that are its lines, in order.</summary>
public sealed record TechniqueGroup(string Title, IReadOnlyList<string> ToolIds, bool IsForDrums = false);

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
        new("Pitch", ["bend-vibrato", "bend-ramp", "hammer-pull-off", "roll-slide", "vibrato-mark", RollCurveTools.VibratoSettingsId]),
        new("Slides", ["slide-shift", "slide-legato", "slide-in-from-below", "slide-in-from-above", "slide-out-down", "slide-out-up", "slide-none"]),
        new("Right hand", ["roll-tapping", "tremolo-picking-last", "slap-and-pop", "pick-stroke", "strum"]),
        new("Touch", ["palm-mute", "let-ring", "dead-note", "ghost-note", "natural-harmonic", "other-harmonics", "harmonic"]),
        new("Accents", ["roll-accent", "roll-staccato"]),
        new("Drums", ["flam", "drum-roll"], IsForDrums: true),
    ];

    /// <summary>The groups that have at least one tool in the registry, each with its tools in order.</summary>
    public static IEnumerable<(TechniqueGroup Group, IReadOnlyList<EditorTool> Tools)> GroupsIn(ToolRegistry registry) =>
        Groups
            .Select(group => (Group: group, Tools: (IReadOnlyList<EditorTool>)group.ToolIds.Select(registry.ForId).OfType<EditorTool>().ToList()))
            .Where(found => found.Tools.Count > 0);

    /// <summary>Whether the tool is a line of the Technique submenu, and for drums only.</summary>
    private static bool? IsDrumLine(EditorTool tool) =>
        Groups.FirstOrDefault(group => group.ToolIds.Contains(tool.Id)) is { } found ? found.IsForDrums : null;

    /// <summary>A technique line is on for a drum track only when it is a drum line, and a drum line only on a drum track; any other tool is not affected.</summary>
    public static bool IsOnForTrack(EditorTool tool, bool isDrumTrack) => IsDrumLine(tool) is not { } isDrumLine || isDrumLine == isDrumTrack;
}
