using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Clear techniques: takes every playing technique off the selected notes in one undo step (the marks Select by criteria lists as Technique, a tie
/// excepted: it is rhythm, not a technique). Texts, lyrics, dynamics and the notes themselves stay. A hammer-on, pull-off or slide also loses its link to
/// the note it goes to (and a bend its tied notes), so no half link is left. A let ring or palm mute that sits on the whole beat is taken off the beat and kept
/// on the notes of it that were not selected.
/// </summary>
public sealed class ClearTechniquesCommand(IReadOnlyList<SelectedItem> items) : NoteEffectCommand(items)
{
    public override string Description => "Clear techniques";

    protected override string NothingChangesSentence => "The selected notes have no technique marks.";

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes) => notes.Any(HasATechnique) ? EffectPlan.Write : EffectPlan.Already;

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        KeepBeatMarksOnTheOtherNotes(beat, notes);
        foreach (var note in notes)
        {
            ClearHammerOnOrPullOff(note);
            ClearSlides(note);
            RollCurveClearCommand.ClearBend(note);
            RollCurveClearCommand.ClearVibrato(note);
            note.IsPalmMute = false;
            note.IsLetRing = false;
            note.IsStaccato = false;
            note.Accentuated = AccentuationType.None;
            note.IsGhost = false;
            note.IsDead = false;
            note.HarmonicType = HarmonicType.None;
        }
    }

    /// <summary>The beats of the notes a link goes to, and of the notes tied after a bent note, so Undo puts them back too.</summary>
    protected override IEnumerable<Beat> AlsoTouched(Beat beat, IReadOnlyList<Note> notes) =>
        notes.SelectMany(LinkedNotes).OfType<Note>().Select(linked => linked.Beat);

    private static bool HasATechnique(Note note) =>
        (NoteFilter.TechniquesOf(note) & ~NoteTechnique.Tie) != NoteTechnique.None
        || note.Beat.IsPalmMute
        || note.Beat.IsLetRing
        || note.Beat.WhammyBarType != WhammyType.None
        || RollCurves.Of(note) is not null;

    private static IEnumerable<Note?> LinkedNotes(Note note)
    {
        yield return note.HammerPullDestination;
        yield return note.HammerPullOrigin;
        yield return note.SlideTarget;
        yield return note.SlideOrigin;
        for (var tied = note.TieDestination; tied is not null; tied = tied.TieDestination)
        {
            yield return tied;
        }
    }

    private static void KeepBeatMarksOnTheOtherNotes(Beat beat, IReadOnlyList<Note> notes)
    {
        var others = beat.Notes.Where(note => !notes.Contains(note)).ToList();
        if (beat.IsPalmMute)
        {
            beat.IsPalmMute = false;
            others.ForEach(note => note.IsPalmMute = true);
        }

        if (beat.IsLetRing)
        {
            beat.IsLetRing = false;
            others.ForEach(note => note.IsLetRing = true);
        }
    }

    private static void ClearHammerOnOrPullOff(Note note)
    {
        if (note.HammerPullDestination is { } destination)
        {
            destination.HammerPullOrigin = null;
        }

        if (note.HammerPullOrigin is { } origin)
        {
            origin.HammerPullDestination = null;
            origin.IsHammerPullOrigin = false;
        }

        note.HammerPullDestination = null;
        note.HammerPullOrigin = null;
        note.IsHammerPullOrigin = false;
    }

    private static void ClearSlides(Note note)
    {
        if (note.SlideTarget is { } target)
        {
            target.SlideOrigin = null;
        }

        note.SlideTarget = null;
        note.SlideInType = SlideInType.None;
        note.SlideOutType = SlideOutType.None;
    }
}
