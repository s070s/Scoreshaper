using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>The slide marks Guitar Pro knows on a note.</summary>
public enum SlideKind
{
    /// <summary>Takes every slide off the note.</summary>
    None,

    /// <summary>Slides to the next note on the string, which is picked again.</summary>
    Shift,

    /// <summary>Slides to the next note on the string, which is not picked again.</summary>
    Legato,

    InFromBelow,
    InFromAbove,
    OutDown,
    OutUp,
}

/// <summary>
/// Sets one slide mark on the selected notes, or takes the slides off. A shift or legato slide needs a note after it on the same string, in the same bar or
/// on the first beat of the next bar (the only slides a Guitar Pro file keeps); a beat where a selected note has none, or is on a track without strings,
/// is skipped and named. A mark that leads into a note
/// replaces the one the note had (an "in" mark replaces the "in" mark, every other mark the "out" mark); a slide also replaces a Guitar Pro bend on the same
/// note, and the message says so. The marks are saved with the song; the MIDI file plays them as a pitch-wheel glide.
/// </summary>
public sealed class SlideCommand(IReadOnlyList<SelectedItem> items, SlideKind kind) : NoteEffectCommand(items)
{
    public override string Description => "Slides";

    protected override string NothingChangesSentence => kind == SlideKind.None ? "The selected notes have no slide." : "The selected notes have this slide already.";

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        bool isPlayable = notes.All(note => note.Beat.Voice.Bar.Staff.IsStringed && (!NeedsTarget || IsKeptByGuitarPro(note)));
        if (!isPlayable)
        {
            return EffectPlan.Skip;
        }

        return notes.All(HasKind) ? EffectPlan.Already : EffectPlan.Write;
    }

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes)
    {
        if (!beat.Voice.Bar.Staff.IsStringed)
        {
            return SkipRules.PitchReasonFor(beat);
        }

        return notes.Any(note => Note.NextNoteOnSameLine(note) is null) ? SkipReason.NoNoteAfter : SkipReason.SlideTooFar;
    }

    /// <summary>
    /// Whether a Guitar Pro file keeps a shift or legato slide of the note. alphaTab links the slide to its target when it reads the file, bar by bar,
    /// before the beats of the next bar are chained: it finds a target in the same bar, or the first beat of the next bar, and drops the slide otherwise.
    /// </summary>
    private static bool IsKeptByGuitarPro(Note note)
    {
        if (Note.NextNoteOnSameLine(note) is not { } target)
        {
            return false;
        }

        int barsAhead = (int)(target.Beat.Voice.Bar.Index - note.Beat.Voice.Bar.Index);
        return barsAhead == 0 || (barsAhead == 1 && target.Beat.Index == 0);
    }

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        foreach (var note in notes)
        {
            Write(note);
            if (kind != SlideKind.None)
            {
                BendSlideExclusion.ClearBend(note); // a bend and a slide exclude each other: the one set second replaces the first
            }
        }
    }

    public override EditResult Apply(Score score)
    {
        var bent = BendSlideExclusion.Selected(score, SelectedItems).Where(BendSlideExclusion.HasBend).ToList();
        var result = base.Apply(score);
        return kind == SlideKind.None ? result : BendSlideExclusion.Say(result, bent.Count(note => !BendSlideExclusion.HasBend(note)), "slide", "bend");
    }

    protected override IEnumerable<Beat> AlsoTouched(Beat beat, IReadOnlyList<Note> notes)
    {
        // The notes a slide links to hold the way back (SlideOrigin), so they go back with the note on an undo.
        // The exact curve a slide takes off is on the first note of a tie.
        var linked = notes.SelectMany(note => new[] { note.SlideTarget, NeedsTarget ? Note.NextNoteOnSameLine(note) : null, SkipRules.FirstOfTie(note) });
        return linked.OfType<Note>().Select(target => target.Beat);
    }

    private bool NeedsTarget => kind is SlideKind.Shift or SlideKind.Legato;

    private bool HasKind(Note note) => kind switch
    {
        SlideKind.None => note.SlideInType == SlideInType.None && note.SlideOutType == SlideOutType.None,
        SlideKind.InFromBelow => note.SlideInType == SlideInType.IntoFromBelow,
        SlideKind.InFromAbove => note.SlideInType == SlideInType.IntoFromAbove,
        SlideKind.Shift => note.SlideOutType == SlideOutType.Shift,
        SlideKind.Legato => note.SlideOutType == SlideOutType.Legato,
        SlideKind.OutDown => note.SlideOutType == SlideOutType.OutDown,
        _ => note.SlideOutType == SlideOutType.OutUp,
    };

    private void Write(Note note)
    {
        switch (kind)
        {
            case SlideKind.InFromBelow:
                note.SlideInType = SlideInType.IntoFromBelow;
                return;
            case SlideKind.InFromAbove:
                note.SlideInType = SlideInType.IntoFromAbove;
                return;
        }

        // An out mark links the note to its target (and back); the link goes first, so a changed mark starts clean.
        Unlink(note);
        note.SlideOutType = kind switch
        {
            SlideKind.Shift => SlideOutType.Shift,
            SlideKind.Legato => SlideOutType.Legato,
            SlideKind.OutDown => SlideOutType.OutDown,
            SlideKind.OutUp => SlideOutType.OutUp,
            _ => SlideOutType.None,
        };
        note.SlideInType = kind == SlideKind.None ? SlideInType.None : note.SlideInType;
    }

    private static void Unlink(Note note)
    {
        if (note.SlideTarget is { } target)
        {
            target.SlideOrigin = null;
        }

        note.SlideTarget = null;
    }
}
