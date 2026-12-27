namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The small set of patterns that ScoreShaper ships (folder <see cref="LibraryPattern.BuiltInFolder"/>), all written by ScoreShaper: melodic rhythms in C major
/// and drum grooves, one 4/4 bar each, and arpeggio and strum settings. They are never stored in the person's file and cannot be renamed, moved or deleted.
/// </summary>
public static class BuiltInPatterns
{
    private const int Bar = 3840;
    private const int Eighth = 480;
    private const int Quarter = 960;
    private const int Sixteenth = 240;
    private const int C3 = 48;
    private const int E3 = 52;
    private const int G3 = 55;
    private const int C4 = 60;
    private const int Kick = 36;
    private const int Snare = 38;
    private const int ClosedHat = 42;
    private const int OpenHat = 46;
    private const int Crash = 49;
    private const int LowTom = 45;
    private const int MidTom = 47;
    private const int HighTom = 50;

    private static readonly int[] None = [];

    /// <summary>Every built-in pattern.</summary>
    public static IReadOnlyList<LibraryPattern> All { get; } =
    [
        Melodic("Eighth pulse", Eighth, [C3], [C3], [C3], [C3], [C3], [C3], [C3], [C3]),
        Melodic("Off-beat stabs", Eighth, None, [C3, G3], None, [C3, G3], None, [C3, G3], None, [C3, G3]),
        Melodic("Sixteenth gallop", Sixteenth, [C3], None, [C3], [C3], [C3], None, [C3], [C3], [C3], None, [C3], [C3], [C3], None, [C3], [C3]),
        Melodic("Walking bass", Quarter, [C3], [50], [E3], [G3]),
        Melodic("Folk arpeggio", Eighth, [C3], [E3], [G3], [C4], [G3], [E3], [G3], [E3]),
        Drums("Rock beat", Eighth, [Kick, ClosedHat], [ClosedHat], [Snare, ClosedHat], [ClosedHat], [Kick, ClosedHat], [ClosedHat], [Snare, ClosedHat], [ClosedHat]),
        Drums("Four on the floor", Eighth, [Kick], [OpenHat], [Kick], [OpenHat], [Kick], [OpenHat], [Kick], [OpenHat]),
        Drums("Half-time groove", Eighth, [Kick, ClosedHat], [ClosedHat], [ClosedHat], [ClosedHat], [Snare, ClosedHat], [ClosedHat], [ClosedHat], [ClosedHat]),
        Drums("Sixteenth hats", Sixteenth, [Kick, ClosedHat], [ClosedHat], [ClosedHat], [ClosedHat], [Snare, ClosedHat], [ClosedHat], [ClosedHat], [ClosedHat],
            [Kick, ClosedHat], [ClosedHat], [Kick, ClosedHat], [ClosedHat], [Snare, ClosedHat], [ClosedHat], [ClosedHat], [ClosedHat]),
        Drums("Tom fill", Sixteenth, [Snare], [Snare], [Snare], [Snare], [HighTom], [HighTom], [MidTom], [MidTom], [LowTom], [LowTom], [LowTom], [LowTom], [Kick, Crash], None, None, None),
        Arpeggio("Up and down eighths", (ArpeggioTool.PatternKey, "Up-Down"), (ArpeggioTool.SubdivisionKey, "1/8")),
        Arpeggio("Travis picking", (ArpeggioTool.PatternKey, "Custom"), (ArpeggioTool.SubdivisionKey, "1/8"), (ArpeggioTool.CustomKey, "1 3 2 3 1 3 2 3")),
        Arpeggio("Harp run", (ArpeggioTool.PatternKey, "Up"), (ArpeggioTool.SubdivisionKey, "1/32")),
        Strum("Folk strum", (StrumTool.RhythmKey, "D-DU-UDU")),
        Strum("Down strokes", (StrumTool.RhythmKey, "D-D-D-D-")),
        Strum("Steady strum", (StrumTool.RhythmKey, "D-U-D-U-"), (StrumTool.SpeedKey, "Fast")),
        Strum("Bass-note strum", (StrumTool.RhythmKey, "D-DU-UDU"), (StrumTool.OrderKey, "6 5 4 3 2 1"), (StrumTool.SpeedKey, "Slow")),
    ];

    /// <summary>A bar written as equal grid steps, each a list of pitches that sounds for the whole step (none = a rest).</summary>
    private static LibraryPattern Notes(string name, bool isDrum, int step, int[][] grid)
    {
        var steps = grid.Select((pitches, index) => new PatternStep(index * step, step, pitches)).Where(entry => entry.Pitches.Count > 0).ToList();
        return new LibraryPattern(name, LibraryPattern.BuiltInFolder, PatternKinds.Notes, new Dictionary<string, string>(), new PatternNotes(Bar, isDrum, 0, "Major", steps));
    }

    private static LibraryPattern Melodic(string name, int step, params int[][] grid) => Notes(name, false, step, grid);

    private static LibraryPattern Drums(string name, int step, params int[][] grid) => Notes(name, true, step, grid);

    private static LibraryPattern Arpeggio(string name, params (string Key, string Value)[] changes) =>
        Settings(name, PatternKinds.Arpeggio, ArpeggioTool.Fields, ArpeggioTool.SettingKeys, changes);

    private static LibraryPattern Strum(string name, params (string Key, string Value)[] changes) =>
        Settings(name, PatternKinds.Strum, StrumTool.Fields, StrumTool.SettingKeys, changes);

    // Every setting is written, the unchanged ones with the window's default: loading must not leave a value of the pattern loaded before.
    private static LibraryPattern Settings(string name, string kind, IReadOnlyList<ToolField> fields, string[] keys, (string Key, string Value)[] changes)
    {
        var values = changes.Aggregate(ToolValues.Defaults(fields), (current, change) => current.With(change.Key, change.Value));
        return new LibraryPattern(name, LibraryPattern.BuiltInFolder, kind, keys.ToDictionary(key => key, values.Text));
    }
}
