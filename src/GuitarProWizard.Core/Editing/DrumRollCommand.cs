using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Drum roll (FR-R11): the selected hits of a drum track get Guitar Pro's tremolo mark (a roll: the drum is struck again and again at the chosen speed for
/// the whole length of the hit), or lose it. The mark belongs to the beat, so a selected hit sets it for the whole beat, as <see cref="TremoloCommand"/> does
/// for pitched tracks, whose stroke count it shares; a hit as short as the speed or longer than three strokes can fill is skipped and named. A beat that
/// is not on a drum staff is skipped too. Undo puts the beats back as they were.
/// </summary>
public sealed class DrumRollCommand(IReadOnlyList<SelectedItem> items, Duration speed, bool isOn) : NoteEffectCommand(items)
{
    public override string Description => isOn ? "Set drum roll" : "Remove drum roll";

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

        int? strokes = TremoloCommand.StrokesFor(beat, speed);
        if (strokes is null)
        {
            return EffectPlan.Skip;
        }

        return beat.TremoloPicking?.Marks == strokes ? EffectPlan.Already : EffectPlan.Write;
    }

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes) =>
        beat.Voice.Bar.Staff.IsPercussion ? SkipReason.LengthDoesNotFit : SkipReason.NotDrum;

    protected override void Write(Beat beat, IReadOnlyList<Note> notes) =>
        beat.TremoloPicking = isOn ? new TremoloPickingEffect { Marks = TremoloCommand.StrokesFor(beat, speed)!.Value } : null;
}
