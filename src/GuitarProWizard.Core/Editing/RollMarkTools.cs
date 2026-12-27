using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The piano roll's guitar techniques and marks as score tools (<see cref="EditorTools"/>): natural, artificial, pinch and tapped harmonics, tapping, tremolo
/// picking, trills, accents, staccato, pick strokes, slap and pop (FR-Q15 to Q25), and "show only notes with a technique" (FR-Q31). Like
/// the marks of <see cref="RollGuitarTools"/> each works on every selected note (<see cref="MarkedNotes"/>) and is one undo step. The rules are in
/// <see cref="RollMarkCommand"/>, <see cref="TrillCommand"/> and <see cref="TremoloCommand"/>; the roll shows every mark as small letters over the note
/// (<see cref="RollMarks"/>). A drum track refuses them all, and a track without strings refuses the ones that need strings.
/// </summary>
public static class RollMarkTools
{
    private const string TypeKey = "type";
    private const string SecondKey = "second";
    private const string FretKey = "fret";
    private const string SpeedKey = "speed";
    private const string TechniqueKey = "technique";
    private const int DefaultTrillFret = 7;
    public const string DrumRefusal = "A drum hit takes no guitar techniques, accents or trills.";
    private static string NoRoll => RollViewTools.ShowRollFirst;
    private const string NoTrillWords = "No trill";
    private const string NoTremoloWords = "No tremolo picking";

    // These belong to the whole beat, so they go on the beat of the selected note itself, not on the first of its tie.
    private const RollMark BeatMarks = RollMark.Tapping | RollMark.AnyPickStroke | RollMark.AnySlapPop | RollMark.Tremolo;

    private static readonly (string Words, RollMark Mark)[] OtherHarmonics =
    [
        ("Artificial harmonic", RollMark.ArtificialHarmonic),
        ("Pinch harmonic", RollMark.PinchHarmonic),
        ("Tapped harmonic", RollMark.TappedHarmonic),
        ("No harmonic", RollMark.None),
    ];

    private static readonly (string Words, RollMark Mark)[] Accents =
    [
        ("Accent", RollMark.Accent),
        ("Heavy accent", RollMark.HeavyAccent),
        ("No accent", RollMark.None),
    ];

    private static readonly (string Words, RollMark Mark)[] PickStrokes =
    [
        ("Down stroke", RollMark.PickDown),
        ("Up stroke", RollMark.PickUp),
        ("No pick stroke", RollMark.None),
    ];

    private static readonly (string Words, RollMark Mark)[] SlapAndPops =
    [
        ("Slap", RollMark.Slap),
        ("Pop", RollMark.Pop),
        ("No slap or pop", RollMark.None),
    ];

    private static readonly (string Words, Duration? Speed)[] TremoloSpeeds =
    [
        ("1/8", Duration.Eighth),
        ("1/16", Duration.Sixteenth),
        ("1/32", Duration.ThirtySecond),
        (NoTremoloWords, null),
    ];

    private static readonly (string Words, TrillSecond? Second)[] TrillSeconds =
    [
        ("Semitone up", TrillSecond.SemitoneUp),
        ("Semitone down", TrillSecond.SemitoneDown),
        ("Chosen fret", TrillSecond.Fret),
        (NoTrillWords, null),
    ];

    private static readonly (string Words, Duration Speed)[] TrillSpeeds =
    [
        ("1/16", Duration.Sixteenth),
        ("1/32", Duration.ThirtySecond),
        ("1/64", Duration.SixtyFourth),
    ];

    public static IReadOnlyList<ToolField> OtherHarmonicFields { get; } = [ToolField.Choice(TypeKey, "Harmonic", OtherHarmonics[0].Words, [.. OtherHarmonics.Select(entry => entry.Words)]).WithKeys("artificial", "pinch", "tapped", "none")];

    public static IReadOnlyList<ToolField> AccentFields { get; } = [ToolField.Choice(TypeKey, "Accent", Accents[0].Words, [.. Accents.Select(entry => entry.Words)]).WithKeys("accent", "heavy-accent", "none")];

    public static IReadOnlyList<ToolField> PickStrokeFields { get; } = [ToolField.Choice(TypeKey, "Pick stroke", PickStrokes[0].Words, [.. PickStrokes.Select(entry => entry.Words)]).WithKeys("down", "up", "none")];

    public static IReadOnlyList<ToolField> SlapAndPopFields { get; } = [ToolField.Choice(TypeKey, "Slap or pop", SlapAndPops[0].Words, [.. SlapAndPops.Select(entry => entry.Words)]).WithKeys("slap", "pop", "none")];

    public static IReadOnlyList<ToolField> TremoloFields { get; } = [ToolField.Choice(SpeedKey, "Speed", TremoloSpeeds[1].Words, [.. TremoloSpeeds.Select(entry => entry.Words)]).WithKeys("eighth", "sixteenth", "thirty-second", "none")];

    /// <summary>The settings of the roll's Trill: where the second note lies (a semitone up or down, or a fret), how fast the two notes alternate, or no trill.</summary>
    public static IReadOnlyList<ToolField> TrillFields { get; } =
    [
        ToolField.Choice(SecondKey, "Second note", TrillSeconds[0].Words, [.. TrillSeconds.Select(entry => entry.Words)]).WithKeys("semitone-up", "semitone-down", "fret", "none"),
        ToolField.Number(FretKey, "Fret", DefaultTrillFret, 0, MusicLimits.HighestFret).ShownOnlyWhen(SecondKey, "Chosen fret"),
        ToolField.Choice(SpeedKey, "Speed", TrillSpeeds[1].Words, [.. TrillSpeeds.Select(entry => entry.Words)]).WithKeys("sixteenth", "thirty-second", "sixty-fourth").ShownOnlyWhen(SecondKey, "Semitone up", "Semitone down", "Chosen fret"),
    ];

    /// <summary>The setting of "Show technique only": the technique to light (any, one, or nothing to show every note as usual).</summary>
    public static IReadOnlyList<ToolField> HighlightFields { get; } = [ToolField.Choice(TechniqueKey, "Technique", RollMarks.AnyChoice, RollMarks.ChoiceWords).WithKeys([.. RollMarks.ChoiceKeys])];

    public static EditResult NaturalHarmonic(EditorScreen screen, ToolValues values) => Toggle(screen, RollMark.NaturalHarmonic, RollMark.AnyHarmonic, needsStrings: true);

    public static EditResult Tapping(EditorScreen screen, ToolValues values) => Toggle(screen, RollMark.Tapping, RollMark.Tapping, needsStrings: true);

    public static EditResult Staccato(EditorScreen screen, ToolValues values) => Toggle(screen, RollMark.Staccato, RollMark.Staccato, needsStrings: false);

    public static EditResult OtherHarmonic(EditorScreen screen, ToolValues values) => Choose(screen, OtherHarmonics, values, RollMark.AnyHarmonic);

    public static EditResult Accent(EditorScreen screen, ToolValues values) => Choose(screen, Accents, values, RollMark.AnyAccent);

    public static EditResult PickStroke(EditorScreen screen, ToolValues values) => Choose(screen, PickStrokes, values, RollMark.AnyPickStroke);

    public static EditResult SlapAndPop(EditorScreen screen, ToolValues values) => Choose(screen, SlapAndPops, values, RollMark.AnySlapPop);

    /// <summary>Tremolo picking at the chosen speed (the Editor's own <see cref="TremoloCommand"/>), or none.</summary>
    public static EditResult TremoloPicking(EditorScreen screen, ToolValues values)
    {
        var speed = Array.Find(TremoloSpeeds, entry => entry.Words == values.Text(SpeedKey)).Speed;
        return Apply(screen, needsStrings: false, TiePiece.Selected, items => speed is { } chosen ? new TremoloCommand(items, chosen) : new RollMarkCommand(items, RollMark.Tremolo, false));
    }

    /// <summary>No tremolo picking takes the mark off: that choice is not the last speed (<see cref="EditorTool.TakingOffKey"/>).</summary>
    public static string? TremoloTakingOffKey(ToolValues values) => values.Text(SpeedKey) == NoTremoloWords ? SpeedKey : null;

    /// <summary>A trill of the chosen second note and speed (the Editor's own <see cref="TrillCommand"/>), or none.</summary>
    public static EditResult Trill(EditorScreen screen, ToolValues values)
    {
        var second = Array.Find(TrillSeconds, entry => entry.Words == values.Text(SecondKey)).Second;
        var speed = Array.Find(TrillSpeeds, entry => entry.Words == values.Text(SpeedKey)).Speed;
        var settings = new TrillSettings(second ?? TrillSecond.SemitoneUp, speed, Fret: values.Int(FretKey));
        return Apply(screen, needsStrings: true, TiePiece.First, items => second is null ? new RollMarkCommand(items, RollMark.Trill, false) : new TrillCommand(items, settings));
    }

    /// <summary>Lights the notes that carry the chosen technique and dims the others (FR-Q31). The song does not change, so there is no undo step.</summary>
    public static EditResult HighlightTechnique(EditorScreen screen, ToolValues values)
    {
        if (screen.RollView is not { } host)
        {
            return EditResult.Refused(NoRoll);
        }

        return host.HighlightTechnique(RollMarks.FromChoice(values.Text(TechniqueKey)));
    }

    /// <summary>Whether the line of this on/off mark would take it off: the menu then says Remove.</summary>
    public static bool HasAlready(EditorScreen screen, IReadOnlyList<SelectedItem> items, RollMark mark, bool needsStrings)
    {
        var marked = MarkedNotes.Of(screen, PieceFor(mark), needsStrings ? MarkStaff.Stringed : MarkStaff.Pitched, items: items);
        return marked.Refusal.Length == 0 && AllHave(marked, mark);
    }

    /// <summary>Turns the mark off (the whole <paramref name="family"/>) when every selected note has it, else on (the roll's menu line is one toggle).</summary>
    private static EditResult Toggle(EditorScreen screen, RollMark mark, RollMark family, bool needsStrings)
    {
        var marked = Pick(screen, needsStrings, PieceFor(mark));
        bool isOn = !AllHave(marked, mark);
        return Apply(screen, marked, items => new RollMarkCommand(items, isOn ? mark : family, isOn));
    }

    // Staccato counts when any part of a tie has it, so one click takes it off a held part too.
    private static bool AllHave(MarkedNotes marked, RollMark mark) => marked.Notes.All(note =>
        (mark == RollMark.Staccato ? SkipRules.TieOf(note) : [note]).Any(part => (RollMarks.Of(part) & mark) != RollMark.None));

    /// <summary>Sets the chosen mark, or takes the whole <paramref name="family"/> off for the entry that has no mark.</summary>
    private static EditResult Choose(EditorScreen screen, (string Words, RollMark Mark)[] entries, ToolValues values, RollMark family)
    {
        var chosen = Array.Find(entries, entry => entry.Words == values.Text(TypeKey)).Mark;
        return Apply(screen, needsStrings: (family & (RollMark.AnyHarmonic | RollMark.AnyPickStroke | RollMark.AnySlapPop)) != RollMark.None, PieceFor(family),
            items => chosen == RollMark.None ? new RollMarkCommand(items, family, false) : new RollMarkCommand(items, chosen, true));
    }

    private static TiePiece PieceFor(RollMark mark) => (mark & BeatMarks) != RollMark.None ? TiePiece.Selected : TiePiece.First;

    private static MarkedNotes Pick(EditorScreen screen, bool needsStrings, TiePiece piece) =>
        MarkedNotes.Of(screen, piece, needsStrings ? MarkStaff.Stringed : MarkStaff.Pitched);

    private static EditResult Apply(EditorScreen screen, bool needsStrings, TiePiece piece, Func<IReadOnlyList<SelectedItem>, IEditCommand> make) =>
        Apply(screen, Pick(screen, needsStrings, piece), make);

    /// <summary>Applies the command for the picked notes as one undo step, or says why none can take the mark.</summary>
    private static EditResult Apply(EditorScreen screen, MarkedNotes marked, Func<IReadOnlyList<SelectedItem>, IEditCommand> make) =>
        marked.Refusal.Length > 0 ? EditResult.Refused(marked.Refusal) : marked.Apply(screen, make(MarkedNotes.ItemsOf(marked.Notes)));
}
