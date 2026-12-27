namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Chord to arpeggio tool: each selected chord becomes an arpeggio of one subdivision per note, in a pattern, that fills
/// exactly the chord's length (<see cref="ArpeggioCommand"/>), repeating the pattern as often as the length needs. The seed makes a Random pattern repeatable; the dialog's Roll button picks a new one.
/// </summary>
public static class ArpeggioTool
{
    /// <summary>The group of the playing-technique tools (arpeggio, strum) in the Tools menus.</summary>
    public const string Group = QuantizeTool.Group;

    internal const string PatternKey = "pattern";
    internal const string SubdivisionKey = "subdivision";
    internal const string CustomKey = "custom";
    internal const string VelocityKey = "velocity";
    internal const string VelocityValueKey = "velocityValue";
    internal const string SwingKey = "swingAmount";
    internal const string GateKey = "gate";
    internal const string OctavesKey = "octaves";
    private const string LibraryFolder = "Arpeggios";
    private const string DefaultCustom = "1 3 2 3";
    private const string FromSourceWords = "From the source notes";
    private const string FixedWords = "Fixed";
    private const string AccentedWords = "Accented";
    private const int DefaultVelocityValue = 100;
    private const int DefaultSwing = SwingMarks.Straight;
    private const int DefaultGate = 80;
    private const int DefaultOctaves = 1;

    private static readonly (string Words, ArpeggioPattern Pattern)[] Patterns =
    [
        ("Up", ArpeggioPattern.Up),
        ("Down", ArpeggioPattern.Down),
        ("Up-Down", ArpeggioPattern.UpDown),
        ("Down-Up", ArpeggioPattern.DownUp),
        ("Random", ArpeggioPattern.Random),
        ("Custom", ArpeggioPattern.Custom),
    ];

    private static readonly (string Words, ArpeggioSubdivision Subdivision)[] Subdivisions =
    [
        ("1/8", ArpeggioSubdivision.Eighth),
        ("1/16", ArpeggioSubdivision.Sixteenth),
        ("1/32", ArpeggioSubdivision.ThirtySecond),
        ("1/8 triplet", ArpeggioSubdivision.EighthTriplet),
        ("1/16 triplet", ArpeggioSubdivision.SixteenthTriplet),
    ];

    /// <summary>The settings of the Chord to arpeggio dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(PatternKey, "Pattern", Patterns[0].Words, [.. Patterns.Select(entry => entry.Words)]).WithKeys("up", "down", "up-down", "down-up", "random", "custom"),
        ToolField.Choice(SubdivisionKey, "Note length", Subdivisions[0].Words, [.. Subdivisions.Select(entry => entry.Words)]).WithKeys("eighth", "sixteenth", "thirty-second", "eighth-triplet", "sixteenth-triplet"),
        ToolField.Number(GateKey, "Gate (%)", DefaultGate, 1, ArpeggioCommand.FullGate)
            .Explained("How much of its time each note sounds; the notes stay written as they are. Below 100 a Guitar Pro save says that lengths were rounded.")
            .MissingMeans("100"),
        ToolField.Number(OctavesKey, "Octaves", DefaultOctaves, 1, ArpeggioCommand.MostOctaves)
            .Explained("More than 1 plays the chord's notes again an octave higher; a note the strings cannot play is left out and named.")
            .MissingMeans("1"),
        ToolField.OrderList(CustomKey, "Custom order", DefaultCustom, ArpeggioCommand.MostCustomNumber, CheckCustom).Explained("One drop-down for each note; 1 is the lowest note.").ShownOnlyWhen(PatternKey, "Custom"),
        ToolField.Choice(VelocityKey, "Velocity", FromSourceWords, FromSourceWords, FixedWords, AccentedWords).WithKeys("from-source", "fixed", "accented"),
        ToolField.Number(VelocityValueKey, "Velocity value", DefaultVelocityValue, NotePerformance.MinVelocity, NotePerformance.MaxVelocity).Explained("The velocity of the accented notes when Accented is chosen.").ShownOnlyWhen(VelocityKey, FixedWords, AccentedWords),
        ToolField.Number(SwingKey, "Swing amount (%)", DefaultSwing, SwingMarks.Straight, SwingMarks.Hardest).Explained("50 is straight."),
        HumanizeNotes.SeedField.ShownOnlyWhen(PatternKey, Patterns[4].Words),
        .. ToolLibrary.Fields,
    ];

    /// <summary>The settings a saved arpeggio pattern holds (the seed belongs to one run, not to the pattern).</summary>
    internal static readonly string[] SettingKeys = [PatternKey, SubdivisionKey, CustomKey, VelocityKey, VelocityValueKey, SwingKey, GateKey, OctavesKey];

    /// <summary>The tool's patterns in the library, for the dialog's Load, Save, Rename and Delete buttons.</summary>
    public static ISavedToolItems Saved => ToolLibrary.Saved(PatternKinds.Arpeggio, LibraryFolder, Fields, SettingKeys);

    /// <summary>
    /// Turns the selected chords into arpeggios with the dialog settings (or the library pattern they name), as one undo step; the settings can be saved to the
    /// Pattern library first. A success message names the beats that were skipped and left.
    /// </summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        var (resolved, problem) = ToolLibrary.Resolve(PatternKinds.Arpeggio, LibraryFolder, Fields, SettingKeys, values, saves: true);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var (pattern, subdivision, custom) = Read(resolved);
        return screen.Apply(new ArpeggioCommand(screen.Selection.Items, pattern, subdivision, custom, resolved.Int(HumanizeNotes.SeedKey), ReadVelocity(resolved), resolved.Int(SwingKey), resolved.Int(GateKey), resolved.Int(OctavesKey)));
    }

    /// <summary>The sentence under the settings: how many chords are selected and what they become.</summary>
    public static string Preview(EditorScreen screen, ToolValues dialogValues)
    {
        var (values, libraryProblem) = ToolLibrary.Resolve(PatternKinds.Arpeggio, LibraryFolder, Fields, SettingKeys, dialogValues, saves: false);
        if (libraryProblem.Length > 0)
        {
            return libraryProblem;
        }

        var beats = new List<AlphaTab.Model.Beat>();
        string problem = ChordWriting.CollectBeats(screen.Score, screen.Selection.Items, beats);
        if (problem.Length > 0)
        {
            return problem;
        }

        int chords = beats.Count(beat => beat.Notes.Count > 1);
        if (chords == 0)
        {
            return "No chord is selected: an arpeggio needs a beat with two or more notes.";
        }

        string pattern = values.Text(PatternKey).ToLowerInvariant();
        string length = values.Text(SubdivisionKey).ToLowerInvariant();
        string sentence = $"{chords} {(chords == 1 ? "chord becomes an arpeggio" : "chords become arpeggios")} of {length} notes, {pattern}.";
        var (chosenPattern, subdivision, custom) = Read(values);
        int tooShort = ArpeggioCommand.TooShortChords(beats, chosenPattern, subdivision, custom, values.Int(HumanizeNotes.SeedKey), values.Int(OctavesKey));
        return tooShort == 0 ? sentence : $"{sentence} {ArpeggioCommand.TooShortSentence(tooShort)}";
    }

    private static (ArpeggioPattern Pattern, ArpeggioSubdivision Subdivision, IReadOnlyList<int> Custom) Read(ToolValues values) =>
        (Array.Find(Patterns, entry => entry.Words == values.Text(PatternKey)).Pattern,
            Array.Find(Subdivisions, entry => entry.Words == values.Text(SubdivisionKey)).Subdivision,
            ArpeggioCommand.ParseCustom(values.Text(CustomKey)));

    private static ArpeggioVelocity ReadVelocity(ToolValues values) => values.Text(VelocityKey) switch
    {
        FixedWords => new ArpeggioVelocity(ArpeggioVelocityMode.Fixed, values.Int(VelocityValueKey)),
        AccentedWords => new ArpeggioVelocity(ArpeggioVelocityMode.Accented, values.Int(VelocityValueKey)),
        _ => ArpeggioVelocity.FromSource,
    };

    private static string CheckCustom(string text) =>
        ArpeggioCommand.ParseCustom(text).Count > 0 || text.Trim().Length == 0
            ? ""
            : $"Custom order: type note numbers from 1 to {ArpeggioCommand.MostCustomNumber}, such as 1 3 2 4.";
}
