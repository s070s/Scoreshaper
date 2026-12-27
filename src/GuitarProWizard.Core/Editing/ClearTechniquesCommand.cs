using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Clear techniques: takes every playing technique off the selected notes in one undo step (the marks Select by criteria lists as Technique, a tie
/// excepted: it is rhythm, not a technique, and a dead note (x), which says that no pitch is played). Texts, lyrics, dynamics, dead notes and the notes themselves stay. A hammer-on, pull-off or slide also loses its link to
/// the note it goes to (and a bend its tied notes), so no half link is left. A harmonic belongs to the whole held note, so it comes off every
/// part of the tie, also the parts before the selected note. Let ring and palm mute come off the selected notes only; finishing the bar
/// works the line of the beat out again. Marks of the whole beat (tapping, pick stroke, fade, whammy bar and the like) go only when all its notes are selected;
/// the vibrato of the beat stays on the notes that are not selected.
/// </summary>
public sealed class ClearTechniquesCommand(IReadOnlyList<SelectedItem> items) : NoteEffectCommand(items)
{
    public override string Description => "Clear techniques";

    protected override string NothingChangesSentence =>
        isWhammyKept ? WhammyKeptSentence : hasDeadNote ? DeadNotesStaySentence : "The selected notes have no technique marks.";

    private const int NoTrill = -1;
    private const string WhammyKeptSentence = "The whammy bar belongs to the whole chord: select all its notes to take it off.";

    private const string DeadNotesStaySentence = "Dead notes (x) stay as they are. Use Dead note in the Note menu to change them.";

    private bool isWhammyKept;
    private bool hasDeadNote;

    public override EditResult Apply(Score score)
    {
        isWhammyKept = false;
        hasDeadNote = false;
        var result = base.Apply(score);
        if (!result.Success || !isWhammyKept)
        {
            return result;
        }

        return result with { Message = result.Message.Length > 0 ? $"{result.Message} {WhammyKeptSentence}" : WhammyKeptSentence };
    }

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        bool isWholeBeat = IsWholeBeat(beat, notes);
        isWhammyKept |= !isWholeBeat && beat.WhammyBarType != WhammyType.None;
        hasDeadNote |= notes.Any(note => note.IsDead);
        bool hasAMark = notes.Any(note => HasATechnique(note, isWholeBeat)) || (isWholeBeat && HasABeatMark(beat));
        return hasAMark ? EffectPlan.Write : EffectPlan.Already;
    }

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        LetRingAndPalmMute.TakeLetRingOff(notes);
        VibratoMarkCommand.KeepBeatVibratoOnOtherNotes(beat, notes);
        foreach (var note in notes)
        {
            ClearHammerOnOrPullOff(note);
            ClearSlides(note);
            RollCurveClearCommand.ClearNoteBend(note);
            RollCurveClearCommand.ClearVibrato(note);
            note.IsPalmMute = false;
            note.IsStaccato = false;
            note.Accentuated = AccentuationType.None;
            note.IsGhost = false;
            ClearHarmonic(note);
            note.TrillValue = NoTrill;
            note.IsLeftHandTapped = false;
            note.Ornament = NoteOrnament.None;
        }

        if (IsWholeBeat(beat, notes))
        {
            RollCurveClearCommand.ClearWhammy(beat);
            ClearBeatMarks(beat);
        }
    }

    private static void ClearHarmonic(Note note)
    {
        foreach (var part in PartsOfTie(note))
        {
            part.HarmonicType = HarmonicType.None;
        }
    }

    private static IEnumerable<Note> PartsOfTie(Note note)
    {
        for (var part = MusicReader.TieStart(note); part is not null; part = part.TieDestination)
        {
            yield return part;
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

    // The whammy bar counts only when all notes of its beat are selected, also as the curve of a note.
    private static bool HasATechnique(Note note, bool isWholeBeat) =>
        (NoteFilter.TechniquesOf(note) & ~(NoteTechnique.Tie | NoteTechnique.Dead)) != NoteTechnique.None
        || note.IsTrill || note.IsLeftHandTapped || note.Ornament != NoteOrnament.None
        || (isWholeBeat && note.Beat.WhammyBarType != WhammyType.None)
        || (RollCurves.Of(note) is { } curve && (isWholeBeat || curve.Source != RollCurveSource.Whammy));

    private static IEnumerable<Note?> LinkedNotes(Note note)
    {
        yield return note.HammerPullDestination;
        yield return note.HammerPullOrigin;
        yield return note.SlideTarget;
        yield return note.SlideOrigin;
        // From the first note of the tie on: the harmonic comes off the parts before the note too.
        foreach (var part in PartsOfTie(note))
        {
            yield return part;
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
