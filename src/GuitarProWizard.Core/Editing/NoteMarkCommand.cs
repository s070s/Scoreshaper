using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// One technique mark that is a plain on/off setting of a note. <paramref name="Excludes"/> names the marks that cannot be on together with it:
/// turning this one on turns those off on the same notes (other marks of the note stay).
/// </summary>
public sealed record NoteFlag(string Name, Func<Note, bool> Has, Action<Note, bool> Set, bool AppliesToDrums, IReadOnlyList<string> Excludes)
{
    public static readonly NoteFlag PalmMute = new("Palm mute", note => note.IsPalmMute, (note, isOn) => note.IsPalmMute = isOn, false, []);

    public static readonly NoteFlag LetRing = new("Let ring", note => note.IsLetRing, (note, isOn) => note.IsLetRing = isOn, false, []);

    public static readonly NoteFlag DeadNote = new("Dead note", note => note.IsDead, (note, isOn) => note.IsDead = isOn, false, []);

    public static readonly NoteFlag GhostNote = new("Ghost note", note => note.IsGhost, (note, isOn) => note.IsGhost = isOn, true, []);

    /// <summary>Every mark, so a mark can find the marks it excludes by name.</summary>
    public static readonly IReadOnlyList<NoteFlag> All = [PalmMute, LetRing, DeadNote, GhostNote];

    // The articulations of the Technique menu (Technique menu only, so they are not in All, which the Details panel lists). A note has one accent type
    // (accent, heavy accent or tenuto), so each of the three turns the other two off; staccato is a setting of its own. All of them apply to drum hits.
    public static readonly NoteFlag Accent = Articulation("Accent", AccentuationType.Normal, ["Heavy accent", "Tenuto"]);

    public static readonly NoteFlag HeavyAccent = Articulation("Heavy accent", AccentuationType.Heavy, ["Accent", "Tenuto"]);

    public static readonly NoteFlag Tenuto = Articulation("Tenuto", AccentuationType.Tenuto, ["Accent", "Heavy accent"]);

    public static readonly NoteFlag Staccato = new("Staccato", note => note.IsStaccato, (note, isOn) => note.IsStaccato = isOn, true, []);

    /// <summary>The circled string number a note draws on the tab (Technique menu only, like the articulations).</summary>
    public static readonly NoteFlag StringNumber = new("Circled string number", note => note.ShowStringNumber, (note, isOn) => note.ShowStringNumber = isOn, false, []);

    /// <summary>The articulation marks, the marks a <see cref="NoteMarkCommand"/> of an articulation knows to turn off.</summary>
    public static readonly IReadOnlyList<NoteFlag> Articulations = [Accent, HeavyAccent, Tenuto, Staccato];

    private static NoteFlag Articulation(string name, AccentuationType type, IReadOnlyList<string> excludedNames) => new(
        name,
        note => note.Accentuated == type,
        (note, isOn) =>
        {
            if (isOn)
            {
                note.Accentuated = type;
            }
            else if (note.Accentuated == type)
            {
                note.Accentuated = AccentuationType.None;
            }
        },
        true,
        excludedNames);
}

/// <summary>
/// The shared base of the stage 2 marks that are a setting of the note: one undo step for the whole selection (the <see cref="NoteEffectCommand"/> snapshot),
/// beats that cannot take the mark skipped and named in the message, a mark that is meaningless on drums refused with a sentence naming the track kind
/// (or skipped on the drum beats of a mixed selection), the marks this one excludes turned off on the same notes, and the bar rules checked before the
/// change is accepted. The undo step is named "Add palm mute" or "Remove palm mute".
/// </summary>
public abstract class NoteMarkCommand(IReadOnlyList<SelectedItem> items, NoteFlag mark, bool isOn, IReadOnlyList<NoteFlag>? knownMarks = null) : NoteEffectCommand(items)
{
    private IReadOnlyList<NoteFlag> Known => knownMarks ?? NoteFlag.All;

    private bool DecidesLength => mark == NoteFlag.PalmMute || mark == NoteFlag.LetRing || mark == NoteFlag.DeadNote || mark == NoteFlag.Staccato;

    public override string Description => $"{(isOn ? "Add" : "Remove")} {mark.Name.ToLowerInvariant()}";

    protected override string NothingChangesSentence => isOn ? $"The selected notes have {mark.Name.ToLowerInvariant()} already." : $"The selected notes have no {mark.Name.ToLowerInvariant()}.";

    protected override string RefusalFor(IReadOnlyCollection<Beat> beats) =>
        !mark.AppliesToDrums && beats.All(beat => beat.Voice.Bar.Staff.IsPercussion) ? $"{mark.Name} does not apply to a drum track." : "";

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        if (!mark.AppliesToDrums && beat.Voice.Bar.Staff.IsPercussion)
        {
            return EffectPlan.Skip;
        }

        var parts = PartsToMark(notes);
        bool isDone = isOn
            ? parts.All(note => mark.Has(note) && !ExcludedMarks().Any(excluded => excluded.Has(note)))
            : !parts.Any(mark.Has);
        return isDone ? EffectPlan.Already : EffectPlan.Write;
    }

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes) => SkipReason.MarkNotOnDrums;

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        foreach (var note in PartsToMark(notes))
        {
            mark.Set(note, isOn);
            if (!isOn)
            {
                continue;
            }

            foreach (var excluded in ExcludedMarks())
            {
                excluded.Set(note, false);
            }

            if (DecidesLength)
            {
                NoteLength.LetMarkDecide(note);
            }
        }
    }

    protected override IEnumerable<Beat> AlsoTouched(Beat beat, IReadOnlyList<Note> notes) =>
        notes.Select(SkipRules.FirstOfTie).Concat(PartsToMark(notes)).Select(note => note.Beat);

    /// <summary>The x of a muted note belongs to the whole held note (see HeldNoteFixer), so it goes on and off on every part of the tie; other marks go on the selected parts.</summary>
    private List<Note> PartsToMark(IReadOnlyList<Note> notes) => mark == NoteFlag.DeadNote ? [.. notes.SelectMany(SkipRules.TieOf).Distinct()] : [.. notes];

    private IEnumerable<NoteFlag> ExcludedMarks() => Known.Where(other => mark.Excludes.Contains(other.Name));
}

/// <summary>Palm mute on the selected notes (the proof that a mark needs only its declaration on <see cref="NoteMarkCommand"/>).</summary>
public sealed class PalmMuteCommand(IReadOnlyList<SelectedItem> items, bool isOn = true) : NoteMarkCommand(items, NoteFlag.PalmMute, isOn);

/// <summary>Let ring on the selected notes, or off.</summary>
public sealed class LetRingCommand(IReadOnlyList<SelectedItem> items, bool isOn = true) : NoteMarkCommand(items, NoteFlag.LetRing, isOn);

/// <summary>Dead (muted, written x) on the selected notes, or off.</summary>
public sealed class DeadNoteCommand(IReadOnlyList<SelectedItem> items, bool isOn = true) : NoteMarkCommand(items, NoteFlag.DeadNote, isOn);

/// <summary>Ghost note (soft, in brackets) on the selected notes, or off.</summary>
public sealed class GhostNoteCommand(IReadOnlyList<SelectedItem> items, bool isOn = true) : NoteMarkCommand(items, NoteFlag.GhostNote, isOn);

/// <summary>An articulation (accent, heavy accent, staccato or tenuto) on the selected notes, or off; it works on drum hits too, and an accent type turns the other two off.</summary>
public sealed class ArticulationCommand(IReadOnlyList<SelectedItem> items, NoteFlag mark, bool isOn = true) : NoteMarkCommand(items, mark, isOn, NoteFlag.Articulations);

/// <summary>The run of one articulation line of the Technique menu: the selected notes get the mark, or lose it when every one of them has it already (the toggle rule of the other marks).</summary>
public static class ArticulationTool
{
    public static Func<EditorScreen, ToolValues, EditResult> RunMark(NoteFlag mark) => (screen, _) =>
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(screen.Score, screen.Selection.Items, notesByBeat);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        bool isOn = !notesByBeat.Values.SelectMany(notes => notes).All(mark.Has);
        return screen.Apply(new ArticulationCommand(screen.Selection.Items, mark, isOn));
    };

    /// <summary>Whether every note of the items has the mark, so its line would take it off.</summary>
    public static bool HasAlready(EditorScreen screen, IReadOnlyList<SelectedItem> items, NoteFlag mark)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(screen.Score, items, notesByBeat);
        var notes = notesByBeat.Values.SelectMany(onBeat => onBeat).ToList();
        return problem.Length == 0 && notes.Count > 0 && notes.All(mark.Has);
    }
}

/// <summary>The command of each mark of <see cref="NoteFlag.All"/>, for a place that works with a mark by its name (the Details panel).</summary>
public static class NoteMarkCommands
{
    public static NoteMarkCommand For(NoteFlag mark, IReadOnlyList<SelectedItem> items, bool isOn) => mark switch
    {
        _ when mark == NoteFlag.PalmMute => new PalmMuteCommand(items, isOn),
        _ when mark == NoteFlag.LetRing => new LetRingCommand(items, isOn),
        _ when mark == NoteFlag.DeadNote => new DeadNoteCommand(items, isOn),
        _ => new GhostNoteCommand(items, isOn),
    };
}
