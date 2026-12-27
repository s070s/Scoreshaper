using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>What a note shows of its accidental: the sign always (a courtesy accidental; the dialog does not offer it, alphaTab 1.8.4 never draws it), no sign, or whatever the key and the bar say.</summary>
public enum AccidentalShow
{
    Shown,
    None,
    Automatic,
}

/// <summary>
/// Sets whether the selected notes show their accidental: <see cref="AccidentalShow.Shown"/> always writes the sign (a natural sign for a white key, a sharp or a flat for a black
/// key, by the key of the bar), <see cref="AccidentalShow.None"/> writes none, <see cref="AccidentalShow.Automatic"/> leaves it to the key and the bar. The sound is not changed.
/// A Guitar Pro save keeps the shown sign; it brings back "no sign" as a natural sign (probe RHY-021), which the save check names in its warning. Brackets around the sign are not
/// built: alphaTab has no field for them. One undo step.
/// </summary>
public sealed class AccidentalCommand(IReadOnlyList<SelectedItem> items, AccidentalShow show) : NoteEffectCommand(items)
{
    private static readonly int[] BlackKeys = [1, 3, 6, 8, 10];

    private const int SemitonesInOctave = 12;

    public override string Description => show switch
    {
        AccidentalShow.Shown => "Show accidental",
        AccidentalShow.None => "Hide accidental",
        _ => "Write accidental as the key says",
    };

    protected override string NothingChangesSentence => "The selected notes show their accidental like this already.";

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        if (beat.Voice.Bar.Staff.IsPercussion)
        {
            return EffectPlan.Skip;
        }

        return notes.All(IsAlready) ? EffectPlan.Already : EffectPlan.Write;
    }

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes) => SkipReason.Drum;

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        foreach (var note in notes)
        {
            note.AccidentalMode = ModeFor(note);
        }
    }

    /// <summary>
    /// True when the note is drawn as asked. alphaTab draws a forced sign exactly like the plain rules when it is the sign <see cref="SignOf"/> names (it only ever draws a
    /// sign the key or the bar does not already give), and the Guitar Pro reader forces a mode on every note it opens: so for "as the key says" such a note counts as
    /// already done, and no rewrite of the note is needed.
    /// </summary>
    private bool IsAlready(Note note)
    {
        if (note.AccidentalMode == ModeFor(note))
        {
            return true;
        }

        // In a key with six signs a white key has the name of its neighbour (C flat, E sharp): a forced natural draws another name there.
        return show == AccidentalShow.Automatic && !IsNamedAsItsNeighbour(note) && note.AccidentalMode == SignOf(note);
    }

    /// <summary>The mode that gives the note the asked look.</summary>
    private NoteAccidentalMode ModeFor(Note note) => show switch
    {
        AccidentalShow.None => NoteAccidentalMode.ForceNone,
        AccidentalShow.Automatic => NoteAccidentalMode.Default,
        _ => SignOf(note),
    };

    /// <summary>A natural sign for a white key; for a black key a flat in a flat key, else a sharp. Both as the staff is written, not as it sounds.</summary>
    private static NoteAccidentalMode SignOf(Note note)
    {
        if (!BlackKeys.Contains(WrittenPitchClass(note)))
        {
            return NoteAccidentalMode.ForceNatural;
        }

        return WrittenKeySignature.Shown(note.Beat.Voice.Bar) < 0 ? NoteAccidentalMode.ForceFlat : NoteAccidentalMode.ForceSharp;
    }

    private static bool IsNamedAsItsNeighbour(Note note)
    {
        int pitchClass = WrittenPitchClass(note);
        var name = WrittenNoteNames.Spell(pitchClass, WrittenKeySignature.Shown(note.Beat.Voice.Bar), NoteAccidentalMode.Default);
        return name.Alter != 0 && !BlackKeys.Contains(pitchClass);
    }

    /// <summary>0 (C) to 11 (B) of the note as it is drawn: a staff with a written pitch shows it higher or lower than it sounds.</summary>
    private static int WrittenPitchClass(Note note) =>
        (int)(((note.DisplayValueWithoutBend % SemitonesInOctave) + SemitonesInOctave) % SemitonesInOctave);
}

/// <summary>The "Show accidental" dialog and the "no sign" look as a mark the shared stage 3 rules know (the save check warns that a Guitar Pro file shows it as a natural sign).</summary>
public static class AccidentalTool
{
    public const string Group = "Pitch";

    private const string ShowKey = "show";
    private const string NoSign = "No sign";
    private const string AsKey = "As the key says";

    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(ShowKey, "Accidental", NoSign, NoSign, AsKey).WithKeys("none", "automatic"),
    ];

    /// <summary>A beat with a note written with no sign. The file brings it back as a natural sign, so the save check only warns (probe RHY-021).</summary>
    public static Stage3Mark Hidden { get; } = new(
        "hidden accidental",
        beat => beat.Notes.Any(note => note.AccidentalMode == NoteAccidentalMode.ForceNone) ? "no sign" : null,
        (beat, _) => beat.Notes.ToList().ForEach(note => note.AccidentalMode = NoteAccidentalMode.ForceNone),
        beat => beat.Notes.Where(note => note.AccidentalMode == NoteAccidentalMode.ForceNone).ToList().ForEach(note => note.AccidentalMode = NoteAccidentalMode.Default),
        AppliesToDrums: false,
        RoundedWhat: "came back as a natural sign");

    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        var show = values.Text(ShowKey) switch
        {
            NoSign => AccidentalShow.None,
            AsKey => AccidentalShow.Automatic,
            _ => AccidentalShow.None,
        };
        return screen.Apply(new AccidentalCommand(screen.Selection.Items, show));
    }
}
