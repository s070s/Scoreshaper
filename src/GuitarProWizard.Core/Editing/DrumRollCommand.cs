using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Drum roll (FR-R11): the selected hits of a drum track get Guitar Pro's tremolo mark (a roll: the drum is struck again and again at the chosen speed for
/// the whole length of the hit), or lose it. The mark belongs to the beat, so a selected hit sets it for the whole beat, as <see cref="TremoloCommand"/> does
/// for pitched tracks, whose speeds it shares; a hit no longer than one stroke is skipped and named, and grace hits (the small hit of a flam) get no roll.
/// A beat that is not on a drum staff is skipped too. Undo puts the beats back as they were.
/// </summary>
public sealed class DrumRollCommand(IReadOnlyList<SelectedItem> items, Duration speed, bool isOn) : NoteEffectCommand(items)
{
    private readonly List<Note> unchosen = [];

    public override string Description => isOn ? "Set drum roll" : "Remove drum roll";

    public override EditResult Apply(Score score)
    {
        unchosen.Clear();
        return UnchosenNotes.WithSentence(base.Apply(score), UnchosenNotes.RollSentence(unchosen));
    }

    protected override string NothingChangesSentence => isOn ? "The selected hits have this roll already." : "The selected hits have no roll.";

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        if (!beat.Voice.Bar.Staff.IsPercussion)
        {
            return EffectPlan.Skip;
        }

        if (!isOn)
        {
            return beat.TremoloPicking is null ? EffectPlan.Already : EffectPlan.Write;
        }

        if (beat.GraceType != GraceType.None)
        {
            return TremoloCommand.PlanForGrace(beat, SelectedBeats);
        }

        int? marks = TremoloCommand.MarksFor(beat, speed);
        if (marks is null)
        {
            return EffectPlan.Skip;
        }

        return beat.TremoloPicking?.Marks == marks ? EffectPlan.Already : EffectPlan.Write;
    }

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes)
    {
        if (!beat.Voice.Bar.Staff.IsPercussion)
        {
            return SkipReason.NotDrum;
        }

        return beat.GraceType != GraceType.None ? SkipReason.Grace : SkipReason.LengthDoesNotFit;
    }

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        beat.TremoloPicking = isOn ? new TremoloPickingEffect { Marks = TremoloCommand.MarksFor(beat, speed)!.Value } : null;
        if (isOn)
        {
            unchosen.AddRange(UnchosenNotes.Of(beat, notes));
        }
    }
}
