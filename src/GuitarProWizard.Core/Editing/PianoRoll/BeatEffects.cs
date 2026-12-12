using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The effects a beat has because of its notes (whammy bar, tremolo picking, beat vibrato, brush, pick stroke, slap, pop, tap, fade): they travel with
/// a note when the roll moves it, while the things bound to a tick (dynamics, text, chord, lyrics, automations) stay at the tick.
/// </summary>
internal sealed class BeatEffects
{
    private WhammyType whammyType;
    private BendStyle whammyStyle;
    private List<BendPoint>? whammyPoints;
    private Duration? tremoloSpeed;
    private VibratoType vibrato;
    private BrushType brushType;
    private double brushDuration;
    private PickStroke pickStroke;
    private bool isSlap;
    private bool isPop;
    private bool isTap;
    private FadeType fade;

    /// <summary>The effects of the beat, as values (the beat may change or go away later).</summary>
    public static BeatEffects Of(Beat beat) => new()
    {
        whammyType = beat.WhammyBarType,
        whammyStyle = beat.WhammyStyle,
        whammyPoints = beat.WhammyBarPoints?.Select(point => new BendPoint(point.Offset, point.Value)).ToList(),
        tremoloSpeed = beat.TremoloSpeed,
        vibrato = beat.Vibrato,
        brushType = beat.BrushType,
        brushDuration = beat.BrushDuration,
        pickStroke = beat.PickStroke,
        isSlap = beat.Slap,
        isPop = beat.Pop,
        isTap = beat.Tap,
        fade = beat.Fade,
    };

    /// <summary>The effects that go on through a tied piece (tremolo picking, vibrato); the ones that start with a stroke (brush, pick stroke, slap, pop, tap, whammy, fade) are left out.</summary>
    public BeatEffects WithoutAttack() => new() { tremoloSpeed = tremoloSpeed, vibrato = vibrato };

    /// <summary>Gives the beat these effects, or none of them when <paramref name="effects"/> is null.</summary>
    public static void Apply(Beat beat, BeatEffects? effects)
    {
        var source = effects ?? new BeatEffects();
        beat.WhammyBarType = source.whammyType;
        beat.WhammyStyle = source.whammyStyle;
        beat.WhammyBarPoints = source.whammyPoints?.Select(point => new BendPoint(point.Offset, point.Value)).ToList();
        beat.TremoloSpeed = source.tremoloSpeed;
        beat.Vibrato = source.vibrato;
        beat.BrushType = source.brushType;
        beat.BrushDuration = source.brushDuration;
        beat.PickStroke = source.pickStroke;
        beat.Slap = source.isSlap;
        beat.Pop = source.isPop;
        beat.Tap = source.isTap;
        beat.Fade = source.fade;
        // Links alphaTab sets when it finishes the bar; they are worked out again from the points.
        beat.IsContinuedWhammy = false;
        beat.MaxWhammyPoint = null;
        beat.MinWhammyPoint = null;
    }
}
