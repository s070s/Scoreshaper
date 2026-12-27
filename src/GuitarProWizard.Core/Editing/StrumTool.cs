using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Chord to strum tool: an upstroke or downstroke brush with its speed (or none), Let ring on or off, a strum rhythm such as
/// D-DU-UDU written over each chord, and the order of the strings within a strum (<see cref="StrumCommand"/>).
/// </summary>
public static class StrumTool
{
    internal const string DirectionKey = "direction";
    internal const string SpeedKey = "speed";
    internal const string RingKey = "ring";
    internal const string RhythmKey = "rhythm";
    internal const string OrderKey = "order";
    private const string LibraryFolder = "Strums";
    private const string NoBrushWords = "No brush";

    private static readonly (string Words, StrumDirection Direction)[] Directions =
    [
        ("Downstroke", StrumDirection.Down),
        ("Upstroke", StrumDirection.Up),
        (NoBrushWords, StrumDirection.None),
        ("Keep the brush", StrumDirection.Keep),
    ];

    private static readonly (string Words, int Ticks)[] Speeds =
    [
        ("Fast", StrumSettings.FastTicks),
        ("Medium", StrumSettings.MediumTicks),
        ("Slow", StrumSettings.SlowTicks),
        ("Very slow", StrumSettings.VerySlowTicks),
    ];

    private static readonly (string Words, LetRingChoice Choice)[] Rings =
    [
        ("Leave as it is", LetRingChoice.Leave),
        ("On", LetRingChoice.On),
        ("Off", LetRingChoice.Off),
    ];

    /// <summary>The settings of the Chord to strum dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(DirectionKey, "Direction", Directions[0].Words, [.. Directions.Select(entry => entry.Words)]).Explained("Used when no strum rhythm is typed.").WithKeys("downstroke", "upstroke", "no-brush", "keep-brush").ShownOnlyWhen(values => values.Text(RhythmKey).Trim().Length == 0),
        // The speed is the brush's length: it counts with a rhythm or a down or up stroke, and changes nothing for No brush or Keep the brush.
        ToolField.Choice(SpeedKey, "Speed", Speeds[1].Words, [.. Speeds.Select(entry => entry.Words)]).WithKeys("fast", "medium", "slow", "very-slow")
            .ShownOnlyWhen(UsesStrokes),
        ToolField.Choice(RingKey, "Let ring", Rings[0].Words, [.. Rings.Select(entry => entry.Words)]).WithKeys("leave", "on", "off"),
        ToolField.StepPattern(RhythmKey, "Strum rhythm", "", ["D", "U", "-", "D>", "U>"], StrumRhythm.MostSlots, StrumRhythm.Problem).Explained("D is down, U is up, - holds and > accents. Leave it empty for one strum."),
        ToolField.OrderList(OrderKey, "String order", "", StrumRhythm.MostStrings, StrumRhythm.OrderProblem).Explained("1 is the highest string. Leave it empty to order the strings by direction.")
            .ShownOnlyWhen(UsesStrokes),
        .. ToolLibrary.Fields,
    ];

    /// <summary>No brush without a strum rhythm takes the strums off: that choice is not the last stroke (<see cref="EditorTool.TakingOffKey"/>).</summary>
    public static string? TakingOffKey(ToolValues values) =>
        values.Text(DirectionKey) == NoBrushWords && values.Text(RhythmKey).Trim().Length == 0 ? DirectionKey : null;

    /// <summary>The settings a saved strum pattern holds: the whole strum.</summary>
    internal static readonly string[] SettingKeys = [DirectionKey, SpeedKey, RingKey, RhythmKey, OrderKey];

    /// <summary>The tool's patterns in the library, for the dialog's Load, Save, Rename and Delete buttons.</summary>
    public static ISavedToolItems Saved => ToolLibrary.Saved(PatternKinds.Strum, LibraryFolder, Fields, SettingKeys);

    /// <summary>
    /// Sets the strum of the selected beats with the dialog settings (or the library pattern they name), as one undo step; the settings can be saved to the
    /// Pattern library first. A success message names the beats that were skipped and left.
    /// </summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        var (resolved, problem) = ToolLibrary.Resolve(PatternKinds.Strum, LibraryFolder, Fields, SettingKeys, values, saves: true);
        return problem.Length > 0 ? EditResult.Refused(problem) : screen.Apply(new StrumCommand(screen.Selection.Items, Read(resolved)));
    }

    /// <summary>The sentence under the settings: how many chords are selected and what they get.</summary>
    public static string Preview(EditorScreen screen, ToolValues dialogValues)
    {
        var (values, libraryProblem) = ToolLibrary.Resolve(PatternKinds.Strum, LibraryFolder, Fields, SettingKeys, dialogValues, saves: false);
        if (libraryProblem.Length > 0)
        {
            return libraryProblem;
        }

        var beats = new List<Beat>();
        string problem = ChordWriting.CollectBeats(screen.Score, screen.Selection.Items, beats);
        if (problem.Length > 0)
        {
            return problem;
        }

        var settings = Read(values);
        int chords = beats.Count(beat => beat.Notes.Count > 1);
        int notes = beats.Count(beat => beat.Notes.Count > 0);
        bool changesRing = settings.LetRing != LetRingChoice.Leave;
        // A strum rhythm is refused without a chord, so it sets no let ring either.
        bool hasRhythm = settings.Rhythm.Trim().Length > 0;
        if (chords == 0 && (hasRhythm || !(changesRing && notes > 0)))
        {
            return "No chord is selected: a strum needs a beat with two or more notes.";
        }

        if (chords == 0)
        {
            return $"Let ring is {(settings.LetRing == LetRingChoice.On ? "set" : "cleared")} on {notes} {(notes == 1 ? "note" : "notes")}.";
        }

        bool isOne = chords == 1;
        string gets = isOne ? "gets" : "get";
        string what = hasRhythm ? $"{gets} the rhythm {settings.Rhythm.Trim()}" : settings.Direction switch
        {
            StrumDirection.Down => $"{gets} a downstroke",
            StrumDirection.Up => $"{gets} an upstroke",
            StrumDirection.None => $"{gets} no brush",
            _ => isOne ? "keeps its brush" : "keep their brush",
        };
        bool usesOrder = UsesStrokes(values) && beats.Any(beat => beat.Notes.Count > 1 && beat.Voice.Bar.Staff.IsStringed);
        string order = usesOrder && settings.StringOrder.Trim().Length > 0 ? $", strings in the order {settings.StringOrder.Trim()}" : "";
        string ring = changesRing ? $", let ring {values.Text(RingKey).ToLowerInvariant()}" : "";
        return $"{chords} {(isOne ? "chord" : "chords")} {what}{order}{ring}.";
    }

    /// <summary>A rhythm or a down or up stroke strikes the strings one after the other: only then do Speed and String order count.</summary>
    private static bool UsesStrokes(ToolValues values) =>
        values.Text(RhythmKey).Trim().Length > 0 || values.Text(DirectionKey) == Directions[0].Words || values.Text(DirectionKey) == Directions[1].Words;

    private static StrumSettings Read(ToolValues values) => new(
        Array.Find(Directions, entry => entry.Words == values.Text(DirectionKey)).Direction,
        Array.Find(Speeds, entry => entry.Words == values.Text(SpeedKey)).Ticks,
        Array.Find(Rings, entry => entry.Words == values.Text(RingKey)).Choice,
        values.Text(RhythmKey),
        values.Text(OrderKey));
}
