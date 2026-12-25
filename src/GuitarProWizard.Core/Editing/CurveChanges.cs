using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The exact pitch curves a command writes, with what goes along so that a note never has two pitch shapes: a Guitar Pro bend is set to the rounded curve
/// (the page draws only that one; under a vibrato it gets the bend without the swing), and a curve that bends replaces a slide. Undo puts all of it back.
/// </summary>
internal sealed class CurveChanges
{
    private const int EighthToneWheel = RollCurves.SemitoneWheel / 4;

    private readonly PerformanceChanges performances = new();
    private readonly List<Action> undoMarks = [];
    private readonly HashSet<int> targetBars = [];
    private int replacedSlides;

    public bool Any => performances.Any;

    /// <summary>The bar indexes (0-based) of the changed notes and of the notes they slid to.</summary>
    public IReadOnlyList<int> Bars => [.. performances.Bars.Union(targetBars).Order()];

    public void Clear()
    {
        performances.Clear();
        undoMarks.Clear();
        targetBars.Clear();
        replacedSlides = 0;
    }

    /// <summary>The result of a command that changed something, with the sentence about replaced slides.</summary>
    public EditResult Done(string alsoSay = "")
    {
        var result = BendSlideExclusion.Say(EditResult.Done(Bars), replacedSlides, "bend", "slide");
        string message = string.Join(" ", new[] { result.Message, alsoSay }.Where(part => part.Length > 0));
        return result with { Message = message };
    }

    /// <summary>
    /// Gives the note these values; false (and nothing written) when it already has them. <paramref name="bendUnder"/> is the bend under a vibrato
    /// when the command knows it; else it is worked out from the swing.
    /// </summary>
    public bool Write(Note note, NotePerformance next, IReadOnlyList<PitchWheelPoint>? bendUnder = null)
    {
        var earlier = RollCurves.Of(note);
        if (!performances.Write(note, next))
        {
            return false;
        }

        bool isVibrato = RollCurves.KindOf(next.Wheel) == RollCurveKind.Vibrato;
        if (!isVibrato && next.Wheel.Count > 0)
        {
            ReplaceSlides(note);
        }

        if (!BendSlideExclusion.HasGuitarProBend(note))
        {
            return true;
        }

        if (!isVibrato)
        {
            MatchBend(note, next.Wheel);
            return true;
        }

        var under = bendUnder ?? RollVibratoCommand.BendUnderSwing(next.Wheel);
        if (under.All(point => Math.Abs(point.Value) <= EighthToneWheel))
        {
            MatchBend(note, []);
        }
        else if (earlier is not { Source: RollCurveSource.Bend } || !under.SequenceEqual(earlier.Points))
        {
            MatchBend(note, under);
        }

        return true;
    }

    public void Undo()
    {
        foreach (var undo in Enumerable.Reverse(undoMarks))
        {
            undo();
        }

        performances.Undo();
    }

    private void ReplaceSlides(Note first)
    {
        bool hadSlide = false;
        foreach (var piece in SkipRules.TieOf(first).Where(BendSlideExclusion.HasSlide))
        {
            var (slideIn, slideOut, target) = (piece.SlideInType, piece.SlideOutType, piece.SlideTarget);
            var origin = target?.SlideOrigin;
            BendSlideExclusion.ClearSlides(piece);
            undoMarks.Add(() =>
            {
                (piece.SlideInType, piece.SlideOutType, piece.SlideTarget) = (slideIn, slideOut, target);
                if (target is not null)
                {
                    target.SlideOrigin = origin;
                }
            });
            if (target is not null)
            {
                targetBars.Add((int)target.Beat.Voice.Bar.Index);
            }

            hadSlide = true;
        }

        replacedSlides += hadSlide ? 1 : 0;
    }

    /// <summary>The Guitar Pro bend of the note becomes the curve, rounded as a Guitar Pro save rounds it; the pieces tied to it lose their own bends.</summary>
    private void MatchBend(Note first, IReadOnlyList<PitchWheelPoint> curve)
    {
        var rounded = NotePerformanceRounding.BendPointsOf(curve, NoteLength.SoundTicks(first));
        List<(double Offset, double Value)> points = rounded.Count > 0 ? [.. BendSimplifier.Reduced(rounded).Select(point => (point.Offset, point.Value))] : [];
        SetBend(first, points);
        foreach (var piece in SkipRules.TieOf(first).Where(piece => piece != first && BendSlideExclusion.HasGuitarProBend(piece)))
        {
            SetBend(piece, []);
        }
    }

    private void SetBend(Note note, List<(double Offset, double Value)> points)
    {
        var (type, style, oldPoints, highest) = (note.BendType, note.BendStyle, note.BendPoints, note.MaxBendPoint);
        var (isContinued, origin) = (note.IsContinuedBend, note.BendOrigin);
        undoMarks.Add(() =>
        {
            (note.BendType, note.BendStyle, note.BendPoints, note.MaxBendPoint) = (type, style, oldPoints, highest);
            (note.IsContinuedBend, note.BendOrigin) = (isContinued, origin);
        });
        note.BendType = points.Count > 0 ? BendType.Custom : BendType.None;
        note.BendStyle = BendStyle.Default;
        note.BendPoints = null;
        note.MaxBendPoint = null;
        if (points.Count == 0)
        {
            (note.IsContinuedBend, note.BendOrigin) = (false, null);
        }

        foreach (var (offset, value) in points)
        {
            note.AddBendPoint(new BendPoint(offset, value));
        }

        if (points.Count > 0)
        {
            BarRules.ShapeCurve(note);
        }
    }
}
