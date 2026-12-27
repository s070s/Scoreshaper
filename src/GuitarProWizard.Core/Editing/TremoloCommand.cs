using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Turns the selected beats into tremolo picking: Guitar Pro's tremolo mark with a speed of eighth, sixteenth or thirty-second notes (1, 2 or 3 marks), saved
/// with the song; the MIDI file plays the beat's notes again and again at that speed for the whole length of the beat. The speed is the same for every note
/// length. The mark belongs to the beat, so a selected note sets it for the whole chord. A beat no longer than one stroke is skipped and named, and so is a
/// grace note (it takes no time of its own), unless its main note is selected too.
/// </summary>
public sealed class TremoloCommand(IReadOnlyList<SelectedItem> items, Duration speed) : NoteEffectCommand(items)
{
    private readonly List<Note> unchosen = [];

    public override string Description => "Convert to tremolo";

    public override EditResult Apply(Score score)
    {
        unchosen.Clear();
        return UnchosenNotes.WithSentence(base.Apply(score), UnchosenNotes.TremoloSentence(unchosen));
    }

    protected override string NothingChangesSentence => "The selected beats have this tremolo picking already.";

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        if (beat.GraceType != GraceType.None)
        {
            return PlanForGrace(beat, SelectedBeats);
        }

        int? marks = MarksFor(beat, speed);
        if (marks is null)
        {
            return EffectPlan.Skip;
        }

        return beat.TremoloPicking?.Marks == marks ? EffectPlan.Already : EffectPlan.Write;
    }

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes) =>
        beat.GraceType != GraceType.None ? SkipReason.Grace : SkipReason.LengthDoesNotFit;

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        beat.TremoloPicking = new TremoloPickingEffect { Marks = MarksFor(beat, speed)!.Value };
        unchosen.AddRange(UnchosenNotes.Of(beat, notes));
    }

    /// <summary>A grace note is left without a word when its main note is selected too (a selected bar holds both), else it is named.</summary>
    internal static EffectPlan PlanForGrace(Beat grace, IReadOnlyCollection<Beat> selected)
    {
        var main = grace.Voice.Beats.Skip((int)grace.Index + 1).FirstOrDefault(beat => beat.GraceType == GraceType.None);
        return main is not null && selected.Contains(main) ? EffectPlan.Already : EffectPlan.Skip;
    }

    /// <summary>The marks of the speed (the drum roll uses the same); null when the beat is no longer than one stroke, so nothing would repeat.</summary>
    internal static int? MarksFor(Beat beat, Duration speed)
    {
        int strokeTicks = BeatChunker.TicksPerWhole / (int)speed;
        return BarRules.WrittenLength(beat) > strokeTicks ? (int)Math.Log2((double)speed) - 2 : null;
    }
}
