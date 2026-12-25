using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// No bend of the Bend window: each selected written note loses its Guitar Pro bend and an exact curve of its own that is not a vibrato; the other notes of
/// its tie and the beat's whammy bar stay. When a first note loses its bend, a release or hold after it has nothing left to continue, so it goes too and the
/// message says so. One undo step.
/// </summary>
public sealed class NoBendCommand(IReadOnlyList<SelectedItem> items) : NoteEffectCommand(items)
{
    private const int NoHeight = 0;

    private readonly HashSet<Note> selected = [];
    private readonly HashSet<Note> alsoCleared = [];

    public override string Description => "Remove bends";

    protected override string NothingChangesSentence => "The selected notes have no bend.";

    protected override string RefusalFor(IReadOnlyCollection<Beat> beats) =>
        beats.Any(beat => beat.Voice.Bar.Staff.IsPercussion) ? RollCurveCommand.DrumRefusal : "";

    public override EditResult Apply(Score score)
    {
        selected.Clear();
        selected.UnionWith(BendSlideExclusion.Selected(score, SelectedItems));
        alsoCleared.Clear();
        var result = base.Apply(score);
        int count = alsoCleared.Count(note => !selected.Contains(note));
        if (!result.Success || count == 0)
        {
            return result;
        }

        string sentence = $"The release or hold after it had nothing left to continue and was taken off too ({count} {(count == 1 ? "note" : "notes")}).";
        return result with { Message = result.Message.Length > 0 ? $"{result.Message} {sentence}" : sentence };
    }

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes) => notes.Any(BendSlideExclusion.HasBend) ? EffectPlan.Write : EffectPlan.Already;

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        foreach (var note in notes)
        {
            TakeBendOff(note);
        }
    }

    protected override IEnumerable<Beat> AlsoTouched(Beat beat, IReadOnlyList<Note> notes) => notes.SelectMany(SkipRules.TieOf).Select(part => part.Beat);

    private void TakeBendOff(Note note)
    {
        if (NotePerformances.Get(note) is { Wheel.Count: > 0 } values && RollCurves.KindOf(values.Wheel) != RollCurveKind.Vibrato)
        {
            NotePerformances.Set(note, values with { PitchWheel = null });
        }

        if (!BendSlideExclusion.HasGuitarProBend(note))
        {
            return;
        }

        BendSlideExclusion.ClearGuitarProBend(note);
        if (!note.IsTieDestination)
        {
            alsoCleared.UnionWith(BendSlideExclusion.ClearLeftoverContinuations(note, NoHeight));
        }
    }
}
