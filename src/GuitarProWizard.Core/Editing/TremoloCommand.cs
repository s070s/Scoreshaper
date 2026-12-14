using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Turns the selected beats into tremolo picking: Guitar Pro's tremolo mark with a speed of eighth, sixteenth or thirty-second notes, saved with the song;
/// the MIDI file plays the beat's notes again and again at that speed for the whole length of the beat. The mark belongs to the beat, so a selected
/// note sets it for the whole chord. alphaTab counts the mark's strokes on top of the beat's own length (a quarter note with 2 strokes repeats sixteenths, a
/// half note with 2 strokes repeats eighths), so the strokes are worked out from the beat; a beat that needs none (it is as short as the speed) or more
/// than the 3 a Guitar Pro file keeps is skipped and named.
/// </summary>
public sealed class TremoloCommand(IReadOnlyList<SelectedItem> items, Duration speed) : NoteEffectCommand(items)
{
    private const int FewestStrokes = 1;
    private const int MostStrokes = 3;

    public override string Description => "Convert to tremolo";

    protected override string NothingChangesSentence => "The selected beats have this tremolo picking already.";

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        int? strokes = StrokesFor(beat);
        if (strokes is null)
        {
            return EffectPlan.Skip;
        }

        return beat.TremoloPicking?.Marks == strokes ? EffectPlan.Already : EffectPlan.Write;
    }

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes) => SkipReason.LengthDoesNotFit;

    protected override void Write(Beat beat, IReadOnlyList<Note> notes) =>
        beat.TremoloPicking = new TremoloPickingEffect { Marks = StrokesFor(beat)!.Value };

    private int? StrokesFor(Beat beat) => StrokesFor(beat, speed);

    /// <summary>How many strokes make the beat repeat at the speed (the drum roll uses the same count); null when that is not 1 to 3.</summary>
    internal static int? StrokesFor(Beat beat, Duration speed)
    {
        if (beat.Duration <= 0)
        {
            return null;
        }

        double strokes = Math.Log2((double)speed / (double)beat.Duration);
        bool isWhole = strokes == Math.Floor(strokes);
        return isWhole && strokes >= FewestStrokes && strokes <= MostStrokes ? (int)strokes : null;
    }
}
