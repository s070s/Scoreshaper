using AlphaTab.Model;
using AlphaTab.Rendering.Utils;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The effects a beat has because of its notes (whammy bar, tremolo picking, beat vibrato, brush, pick stroke, slap, pop, tap, fade, golpe, rasgueado,
/// wah pedal, barre, slash, dead slap, stem direction, beam break): they travel with a note when the roll moves or copies it, while the things bound to a tick (dynamics, text, chord, lyrics, automations) stay at the tick.
/// </summary>
internal sealed class BeatEffects
{
    private const int NoBarreFret = -1;

    private WhammyType whammyType;
    private BendStyle whammyStyle;
    private List<BendPoint>? whammyPoints;
    private (double Marks, TremoloPickingStyle Style)? tremolo;
    private VibratoType vibrato;
    private BrushType brushType;
    private double brushDuration;
    private PickStroke pickStroke;
    private bool isSlap;
    private bool isPop;
    private bool isTap;
    private FadeType fade;
    private GolpeType golpe;
    private Rasgueado rasgueado;
    private WahPedal wahPedal;
    private BarreShape barreShape;
    private int barreFret = NoBarreFret;
    private bool isSlashed;
    private bool isDeadSlapped;
    private BeamDirection? stemDirection;
    private BeatBeamingMode beamingMode;

    /// <summary>
    /// True when there is no mark at all: a plain note that joins a beat brings none, so it does not take the marks of the others off. The stem
    /// direction and the beam break are no marks, only how the beat is drawn.
    /// </summary>
    public bool IsEmpty =>
        whammyType == WhammyType.None && tremolo is null && vibrato == VibratoType.None && brushType == BrushType.None && pickStroke == PickStroke.None
        && !isSlap && !isPop && !isTap && fade == FadeType.None && golpe == GolpeType.None && rasgueado == Rasgueado.None && wahPedal == WahPedal.None
        && !HasBarre && !isSlashed && !isDeadSlapped;

    public bool HasBarre => barreShape != BarreShape.None;

    /// <summary>True when the beat has this very barre line.</summary>
    public bool IsBarreOf(Beat beat) => HasBarre && beat.BarreShape == barreShape && (int)beat.BarreFret == barreFret;

    /// <summary>These effects with the barre line of <paramref name="other"/>.</summary>
    public BeatEffects WithBarreOf(BeatEffects other)
    {
        var copy = (BeatEffects)MemberwiseClone();
        copy.barreShape = other.barreShape;
        copy.barreFret = other.barreFret;
        return copy;
    }

    /// <summary>These effects without a barre line: for a note that leaves its hand position behind.</summary>
    public BeatEffects WithoutBarre() => WithBarreOf(new BeatEffects());

    /// <summary>The effects of the beat, as values (the beat may change or go away later).</summary>
    public static BeatEffects Of(Beat beat) => new()
    {
        whammyType = beat.WhammyBarType,
        whammyStyle = beat.WhammyStyle,
        whammyPoints = beat.WhammyBarPoints?.Select(point => new BendPoint(point.Offset, point.Value)).ToList(),
        // The marks and the style as they are: a mark is a fixed speed, whatever the length of the piece.
        tremolo = beat.TremoloPicking is { } picking ? (picking.Marks, picking.Style) : null,
        vibrato = beat.Vibrato,
        brushType = beat.BrushType,
        brushDuration = beat.BrushDuration,
        pickStroke = beat.PickStroke,
        isSlap = beat.Slap,
        isPop = beat.Pop,
        isTap = beat.Tap,
        fade = beat.Fade,
        golpe = beat.Golpe,
        rasgueado = beat.Rasgueado,
        wahPedal = beat.WahPedal,
        barreShape = beat.BarreShape,
        barreFret = (int)beat.BarreFret,
        isSlashed = beat.Slashed,
        isDeadSlapped = beat.DeadSlapped,
        stemDirection = beat.PreferredBeamDirection,
        beamingMode = beat.BeamingMode,
    };

    /// <summary>
    /// For an edit that takes the last note of a beat away: every mark the beat had because of its notes goes, so the rest is plain and a note
    /// typed there later is plain too. Text, chord name, lyrics, loudness, crescendo and octave line belong to the time and stay.
    /// </summary>
    public static void ClearNoteMarks(Beat beat)
    {
        WhammyCommand.Clear(beat);
        beat.TremoloPicking = null;
        beat.Vibrato = VibratoType.None;
        beat.BrushType = BrushType.None;
        beat.BrushDuration = 0;
        beat.PickStroke = PickStroke.None;
        beat.Tap = false;
        beat.Slap = false;
        beat.Pop = false;
        beat.Slashed = false;
        beat.DeadSlapped = false;
        beat.Fade = FadeType.None;
        beat.Golpe = GolpeType.None;
        beat.Rasgueado = Rasgueado.None;
        beat.WahPedal = WahPedal.None;
        beat.BarreShape = BarreShape.None;
        beat.BarreFret = NoBarreFret;
    }

    /// <summary>The effects that go on through a tied piece (tremolo picking, vibrato); the ones that start with a stroke (brush, pick stroke, slap, pop, tap, whammy, fade) are left out.</summary>
    public BeatEffects WithoutAttack() => new()
    {
        tremolo = tremolo,
        vibrato = vibrato,
        wahPedal = wahPedal,
        barreShape = barreShape,
        barreFret = barreFret,
        stemDirection = stemDirection,
    };

    /// <summary>Gives the beat these effects, or none of them when <paramref name="effects"/> is null.</summary>
    public static void Apply(Beat beat, BeatEffects? effects)
    {
        var source = effects ?? new BeatEffects();
        beat.WhammyBarType = source.whammyType;
        beat.WhammyStyle = source.whammyStyle;
        beat.WhammyBarPoints = source.whammyPoints?.Select(point => new BendPoint(point.Offset, point.Value)).ToList();
        beat.TremoloPicking = source.tremolo is { } picking ? new TremoloPickingEffect { Marks = picking.Marks, Style = picking.Style } : null;
        beat.Vibrato = source.vibrato;
        beat.BrushType = source.brushType;
        beat.BrushDuration = source.brushDuration;
        beat.PickStroke = source.pickStroke;
        beat.Slap = source.isSlap;
        beat.Pop = source.isPop;
        beat.Tap = source.isTap;
        beat.Fade = source.fade;
        beat.Golpe = source.golpe;
        beat.Rasgueado = source.rasgueado;
        beat.WahPedal = source.wahPedal;
        beat.BarreShape = source.barreShape;
        beat.BarreFret = source.barreFret;
        beat.Slashed = source.isSlashed;
        beat.DeadSlapped = source.isDeadSlapped;
        beat.PreferredBeamDirection = source.stemDirection;
        beat.BeamingMode = source.beamingMode;
        // Links alphaTab sets when it finishes the bar; they are worked out again from the points.
        beat.IsContinuedWhammy = false;
        beat.MaxWhammyPoint = null;
        beat.MinWhammyPoint = null;
    }
}
