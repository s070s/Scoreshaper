using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Clear techniques: takes every playing technique off the selected notes in one undo step (the marks Select by criteria lists as Technique, a tie
/// excepted: it is rhythm, not a technique). Texts, lyrics, dynamics and the notes themselves stay. A hammer-on, pull-off or slide also loses its link to
/// the note it goes to (and a bend its tied notes), so no half link is left. Let ring and palm mute come off the selected notes only; finishing the bar
/// works the line of the beat out again. Marks of the whole beat (tapping, pick stroke, fade and the like) go only when all its notes are selected.
/// </summary>
public sealed class ClearTechniquesCommand(IReadOnlyList<SelectedItem> items) : NoteEffectCommand(items)
{
    public override string Description => "Clear techniques";

    protected override string NothingChangesSentence => "The selected notes have no technique marks.";

    private const int NoTrill = -1;

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes) =>
        notes.Any(HasATechnique) || (IsWholeBeat(beat, notes) && HasABeatMark(beat)) ? EffectPlan.Write : EffectPlan.Already;

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        LetRingAndPalmMute.TakeLetRingOff(notes);
        foreach (var note in notes)
        {
            ClearHammerOnOrPullOff(note);
            ClearSlides(note);
            RollCurveClearCommand.ClearBend(note);
            RollCurveClearCommand.ClearVibrato(note);
            note.IsPalmMute = false;
            note.IsStaccato = false;
            note.Accentuated = AccentuationType.None;
            note.IsGhost = false;
            note.IsDead = false;
            note.HarmonicType = HarmonicType.None;
            note.TrillValue = NoTrill;
            note.IsLeftHandTapped = false;
            note.Ornament = NoteOrnament.None;
        }

        if (IsWholeBeat(beat, notes))
        {
            ClearBeatMarks(beat);
        }
    }

    private static bool IsWholeBeat(Beat beat, IReadOnlyList<Note> notes) => notes.Count == beat.Notes.Count;

    /// <summary>The playing marks a beat has besides its notes; a barre line, a slash and the stems are no techniques.</summary>
    private static bool HasABeatMark(Beat beat) =>
        beat.TremoloPicking is not null || beat.Tap || beat.Slap || beat.Pop || beat.PickStroke != PickStroke.None || beat.BrushType != BrushType.None
        || beat.Fade != FadeType.None || beat.Golpe != GolpeType.None || beat.Rasgueado != Rasgueado.None || beat.WahPedal != WahPedal.None;

    private static void ClearBeatMarks(Beat beat)
    {
        beat.TremoloPicking = null;
        beat.Tap = false;
        beat.Slap = false;
        beat.Pop = false;
        beat.PickStroke = PickStroke.None;
        beat.BrushType = BrushType.None;
        beat.BrushDuration = 0;
        beat.Fade = FadeType.None;
        beat.Golpe = GolpeType.None;
        beat.Rasgueado = Rasgueado.None;
        beat.WahPedal = WahPedal.None;
    }

    /// <summary>The beats of the notes a link goes to, and of the notes tied after a bent note, so Undo puts them back too.</summary>
    protected override IEnumerable<Beat> AlsoTouched(Beat beat, IReadOnlyList<Note> notes) =>
        notes.SelectMany(LinkedNotes).OfType<Note>().Select(linked => linked.Beat);

    private static bool HasATechnique(Note note) =>
        (NoteFilter.TechniquesOf(note) & ~NoteTechnique.Tie) != NoteTechnique.None
        || note.IsTrill || note.IsLeftHandTapped || note.Ornament != NoteOrnament.None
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
