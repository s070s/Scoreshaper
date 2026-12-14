using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The piano roll's guitar techniques and marks as score tools (<see cref="EditorTools"/>): natural, artificial, pinch and tapped harmonics, tapping, tremolo
/// picking, trills, accents, staccato, pick strokes, slap and pop (FR-Q15 to Q25), and "show only notes with a technique" (FR-Q31). Like
/// <see cref="RollGuitarTools"/> each works on the selected notes of the active track as the roll edits it and is one undo step. The rules are in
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
    private const int RollStaff = 0;
    private const int DefaultTrillFret = 7;
    private const string DrumRefusal = "A drum hit takes no guitar techniques, accents or trills.";
    private const string NoStrings = "This track has no strings.";
    private const string NoRoll = "The piano roll shows no track.";
    private const string NoTrillWords = "No trill";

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
        ("Eighth notes", Duration.Eighth),
        ("Sixteenth notes", Duration.Sixteenth),
        ("Thirty-second notes", Duration.ThirtySecond),
        ("No tremolo picking", null),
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
        ("Sixteenth", Duration.Sixteenth),
        ("Thirty-second", Duration.ThirtySecond),
        ("Sixty-fourth", Duration.SixtyFourth),
    ];

    public static IReadOnlyList<ToolField> OtherHarmonicFields { get; } = [ToolField.Choice(TypeKey, "Harmonic", OtherHarmonics[0].Words, [.. OtherHarmonics.Select(entry => entry.Words)]).WithKeys("artificial", "pinch", "tapped", "none")];

    public static IReadOnlyList<ToolField> AccentFields { get; } = [ToolField.Choice(TypeKey, "Accent", Accents[0].Words, [.. Accents.Select(entry => entry.Words)]).WithKeys("accent", "heavy-accent", "none")];

    public static IReadOnlyList<ToolField> PickStrokeFields { get; } = [ToolField.Choice(TypeKey, "Pick stroke", PickStrokes[0].Words, [.. PickStrokes.Select(entry => entry.Words)]).WithKeys("down", "up", "none")];

    public static IReadOnlyList<ToolField> SlapAndPopFields { get; } = [ToolField.Choice(TypeKey, "Slap or pop", SlapAndPops[0].Words, [.. SlapAndPops.Select(entry => entry.Words)]).WithKeys("slap", "pop", "none")];

    public static IReadOnlyList<ToolField> TremoloFields { get; } = [ToolField.Choice(SpeedKey, "Tremolo picking", TremoloSpeeds[1].Words, [.. TremoloSpeeds.Select(entry => entry.Words)]).WithKeys("eighth", "sixteenth", "thirty-second", "none")];

    /// <summary>The settings of the roll's Trill: where the second note lies (a semitone up or down, or a fret), how fast the two notes alternate, or no trill.</summary>
    public static IReadOnlyList<ToolField> TrillFields { get; } =
    [
        ToolField.Choice(SecondKey, "Second note", TrillSeconds[0].Words, [.. TrillSeconds.Select(entry => entry.Words)]).WithKeys("semitone-up", "semitone-down", "fret", "none"),
        ToolField.Number(FretKey, "Fret (for the chosen fret)", DefaultTrillFret, 0, MusicLimits.HighestFret).ShownOnlyWhen(SecondKey, "Chosen fret"),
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
        return Apply(screen, needsStrings: false, items => speed is { } chosen ? new TremoloCommand(items, chosen) : new RollMarkCommand(items, RollMark.Tremolo, false));
    }

    /// <summary>A trill of the chosen second note and speed (the Editor's own <see cref="TrillCommand"/>), or none.</summary>
    public static EditResult Trill(EditorScreen screen, ToolValues values)
    {
        var second = Array.Find(TrillSeconds, entry => entry.Words == values.Text(SecondKey)).Second;
        var speed = Array.Find(TrillSpeeds, entry => entry.Words == values.Text(SpeedKey)).Speed;
        var settings = new TrillSettings(second ?? TrillSecond.SemitoneUp, speed, Fret: values.Int(FretKey));
        return Apply(screen, needsStrings: true, items => second is null ? new RollMarkCommand(items, RollMark.Trill, false) : new TrillCommand(items, settings));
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

    /// <summary>Turns the mark off (the whole <paramref name="family"/>) when every selected note has it, else on (the roll's menu line is one toggle).</summary>
    private static EditResult Toggle(EditorScreen screen, RollMark mark, RollMark family, bool needsStrings)
    {
        var model = RollNoteTools.ModelOf(screen);
        var notes = RollOperationSupport.SelectedNotes(screen.Score, model, RollNoteTools.SelectedItems(screen, model));
        bool isOn = !notes.All(note => (note.Marks & mark) != RollMark.None);
        return Apply(screen, needsStrings, items => new RollMarkCommand(items, isOn ? mark : family, isOn));
    }

    /// <summary>Sets the chosen mark, or takes the whole <paramref name="family"/> off for the entry that has no mark.</summary>
    private static EditResult Choose(EditorScreen screen, (string Words, RollMark Mark)[] entries, ToolValues values, RollMark family)
    {
        var chosen = Array.Find(entries, entry => entry.Words == values.Text(TypeKey)).Mark;
        return Apply(screen, needsStrings: (family & (RollMark.AnyHarmonic | RollMark.AnyPickStroke | RollMark.AnySlapPop)) != RollMark.None,
            items => chosen == RollMark.None ? new RollMarkCommand(items, family, false) : new RollMarkCommand(items, chosen, true));
    }

    /// <summary>Checks the track can take the mark, then applies the command for the selected notes as one undo step.</summary>
    private static EditResult Apply(EditorScreen screen, bool needsStrings, Func<IReadOnlyList<SelectedItem>, IEditCommand> make)
    {
        var staff = screen.Score.Tracks[screen.ActiveTrack].Staves[RollStaff];
        if (staff.IsPercussion)
        {
            return EditResult.Refused(DrumRefusal);
        }

        if (needsStrings && !staff.IsStringed)
        {
            return EditResult.Refused(NoStrings);
        }

        var items = RollCurveTools.SelectedItems(screen);
        return items.Count == 0 ? EditResult.Refused(RollOperationSupport.NoneSelected) : screen.Apply(make(items));
    }
}
