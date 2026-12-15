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

        bool isDone = isOn
            ? notes.All(note => mark.Has(note) && !ExcludedMarks().Any(excluded => excluded.Has(note)))
            : !notes.Any(mark.Has);
        return isDone ? EffectPlan.Already : EffectPlan.Write;
    }

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes) => SkipReason.MarkNotOnDrums;

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        foreach (var note in notes)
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
        }
    }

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
