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
    private bool changedHeldPart;

    public override string Description => "Slides";

    protected override string NothingChangesSentence => kind == SlideKind.None ? "The selected notes have no slide." : "The selected notes have this slide already.";

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        bool isPlayable = notes.All(note =>
            note.Beat.Voice.Bar.Staff.IsStringed && (!NeedsTarget || GuitarProLinks.Keeps(StruckFrom(note), Note.NextNoteOnSameLine(StruckFrom(note)))));
        if (!isPlayable)
        {
            return EffectPlan.Skip;
        }

        // A note that also has a hammer-on (from an older version) is written again, so choosing the slide repairs it.
        bool isAlready = notes.All(HasSlideOnTie) && !(ReplacesHammerOn && notes.Any(BendSlideExclusion.HasHammerOn));
        return isAlready ? EffectPlan.Already : EffectPlan.Write;
    }

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes)
    {
        if (!beat.Voice.Bar.Staff.IsStringed)
        {
            return SkipRules.PitchReasonFor(beat, chosen: notes);
        }

        return notes.Any(note => Note.NextNoteOnSameLine(StruckFrom(note)) is null) ? SkipReason.NoNoteAfter : SkipReason.SlideTooFar;
    }

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        foreach (var note in notes)
        {
            WriteOnTie(note);
            if (kind != SlideKind.None)
            {
                ReplaceBend(StruckFrom(note));
            }

            if (ReplacesHammerOn)
            {
                SkipRules.TieOf(note).ForEach(BendSlideExclusion.ClearHammerOn);
            }
        }
    }

    // A bend and a slide exclude each other: the one set second replaces the first, also on the held parts that went on from the bend.
    private void ReplaceBend(Note note)
    {
        bool wasBent = BendSlideExclusion.HasGuitarProBend(note);
        BendSlideExclusion.ClearBend(note);
        if (wasBent)
        {
            changedHeldPart |= BendSlideExclusion.CarryToHeldParts(note, 0).Count > 0;
        }
    }

    /// <summary>
    /// A slide to the next note leaves from the last part of a tie, so a mark another part has goes. Taking the slides off looks at every part.
    /// </summary>
    private void WriteOnTie(Note note)
    {
        if (kind == SlideKind.None)
        {
            SkipRules.TieOf(note).ForEach(Write);
            return;
        }

        var target = StruckFrom(note);
        if (NeedsTarget)
        {
            SkipRules.TieOf(note).Where(part => part != target && part.SlideOutType != SlideOutType.None).ToList().ForEach(RemoveSlideOut);
        }

        Write(target);
    }

    /// <summary>Only a shift or legato slide goes into the next note; a fall or a pick slide leads nowhere.</summary>
    internal static bool LeadsToNextNote(Note note) => note.SlideOutType is SlideOutType.Shift or SlideOutType.Legato;

    private static void RemoveSlideOut(Note note)
    {
        Unlink(note);
        note.SlideOutType = SlideOutType.None;
    }

    /// <summary>The written note a slide to the next note starts on: the last of a tie, because the next note is struck after the whole tie.</summary>
    private Note StruckFrom(Note note) => NeedsTarget ? SkipRules.TieOf(note)[^1] : note;

    public override EditResult Apply(Score score)
    {
        var bent = BendSlideExclusion.Selected(score, SelectedItems).Where(BendSlideExclusion.HasBend).ToList();
        var hammered = BendSlideExclusion.Selected(score, SelectedItems).Select(SkipRules.FirstOfTie).Distinct().Where(BendSlideExclusion.HasHammerOn).ToList();
        changedHeldPart = false;
        var result = base.Apply(score);
        if (kind == SlideKind.None)
        {
            return result;
        }

        var said = BendSlideExclusion.Say(result, bent.Count(note => !BendSlideExclusion.HasBend(note)), "slide", "bend");
        said = BendSlideExclusion.Say(said, hammered.Count(note => !BendSlideExclusion.HasHammerOn(note)), "slide", "hammer-on or pull-off");
        return BendSlideExclusion.SayHeld(said, changedHeldPart);
    }

    protected override IEnumerable<Beat> AlsoTouched(Beat beat, IReadOnlyList<Note> notes)
    {
        // The notes a slide links to hold the way back (SlideOrigin), so they go back with the note on an undo.
        // The exact curve a slide takes off is on the first note of a tie.
        // Every part of a tie can be written or lose its mark.
        var linked = notes.SelectMany(note => SkipRules.TieOf(note)
            .SelectMany(part => new[] { part, part.SlideTarget, part.HammerPullDestination })
            .Append(NeedsTarget ? Note.NextNoteOnSameLine(StruckFrom(note)) : null));
        return linked.OfType<Note>().Select(target => target.Beat);
    }

    private bool NeedsTarget => kind is SlideKind.Shift or SlideKind.Legato;

    /// <summary>A slide out of the note takes its hammer-on off; a slide into the note goes together with one.</summary>
    private bool ReplacesHammerOn => kind is SlideKind.Shift or SlideKind.Legato or SlideKind.OutDown or SlideKind.OutUp;

    /// <summary>A slide to the next note counts on any part of a tie; "no slide" needs every part without one.</summary>
    private bool HasSlideOnTie(Note note) => kind switch
    {
        SlideKind.None => SkipRules.TieOf(note).All(HasKind),
        SlideKind.Shift or SlideKind.Legato => SkipRules.TieOf(note).Any(HasKind),
        _ => HasKind(note),
    };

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
