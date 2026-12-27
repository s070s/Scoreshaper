using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>The shape of a pitch curve, named as a guitarist names it (FR-Q11).</summary>
public enum RollCurveKind
{
    /// <summary>Rises from the note's pitch and stays up.</summary>
    Bend,

    /// <summary>Rises, then falls back (to a lower point).</summary>
    BendRelease,

    /// <summary>Starts already bent and stays there.</summary>
    PreBend,

    /// <summary>Starts bent and falls back to the note's own pitch.</summary>
    Release,

    /// <summary>Starts bent and falls to a lower bent point.</summary>
    PreBendRelease,

    /// <summary>Swings up and down more than once.</summary>
    Vibrato,

    /// <summary>Goes only below the note (a whammy-bar dip).</summary>
    Dip,

    /// <summary>Never leaves the note's pitch.</summary>
    Flat,
}

/// <summary>Where a curve was read from: the note's exact MIDI wheel, its Guitar Pro bend, its beat's whammy bar, or its Guitar Pro vibrato mark.</summary>
public enum RollCurveSource
{
    Wheel,
    Bend,
    Whammy,
    Vibrato,
}

/// <summary>
/// The pitch curve of one note as the roll draws it (FR-F01): wheel points in time order, the tick counted from the note's start, the value 512 per semitone
/// (<see cref="BendCurve.WheelPerSemitone"/>). The curve of a Guitar Pro vibrato mark is only a wave to look at: it has no points to pick (<see cref="HasPoints"/>).
/// </summary>
public sealed record RollCurve(IReadOnlyList<PitchWheelPoint> Points, RollCurveKind Kind, RollCurveSource Source)
{
    /// <summary>True when the points can be picked and edited; the wave of a Guitar Pro vibrato mark has none.</summary>
    public bool HasPoints => Source != RollCurveSource.Vibrato;

    /// <summary>The words of the curve's kind ("Bend", "Pre-bend and release").</summary>
    public string KindText => RollCurves.KindText(Kind);
}

/// <summary>A curve point under the mouse: the note and the index of the point in its curve.</summary>
public sealed record RollCurveHit(RollNote Note, int Index);

/// <summary>The curve a drag is making now, drawn instead of the note's own until the mouse is released (FR-F03).</summary>
public sealed record RollCurvePreview(SelectedItem Item, IReadOnlyList<PitchWheelPoint> Points, int DraggedIndex);

/// <summary>How far a curve may bend (FR-F12), in whole semitones from the note's own pitch.</summary>
public sealed record RollCurveLimit(int UpSemitones, int DownSemitones)
{
    /// <summary>The default for a guitar: 2 semitones up, 1 down.</summary>
    public static RollCurveLimit Guitar { get; } = new(2, 1);

    public int HighestWheel => UpSemitones * RollCurves.SemitoneWheel;

    public int LowestWheel => -DownSemitones * RollCurves.SemitoneWheel;

    public int Clamp(int wheel) => Math.Clamp(wheel, LowestWheel, HighestWheel);

    /// <summary>
    /// The sum of the curve a note has and what a tool adds, kept inside the limit. A dive or a big bend that goes further already may stay as far as it
    /// goes: <paramref name="curveValue"/> is its height at that point.
    /// </summary>
    public int ClampAround(int sum, int curveValue) => Math.Clamp(sum, Math.Min(LowestWheel, curveValue), Math.Max(HighestWheel, curveValue));

    /// <summary>True when the wheel value is inside the limit.</summary>
    public bool Allows(int wheel) => wheel >= LowestWheel && wheel <= HighestWheel;

    public string Sentence => $"A pitch curve goes at most {RollCurves.Semitones(UpSemitones)} up and {RollCurves.Semitones(DownSemitones)} down. Change it with Bend up and down next to the Point tool ({EditorKeys.ShortcutOf(EditorAction.RollPoint)}).";
}

/// <summary>
/// Reads the pitch curve of a note (FR-F01, FR-Q11, FR-G14, FR-G15) and says how the roll draws, picks and names its points (FR-F09). The note's exact MIDI wheel
/// comes first; else its Guitar Pro bend; else its beat's whammy bar; else its vibrato mark, as a wave.
/// </summary>
public static class RollCurves
{
    /// <summary>The wheel units of one semitone.</summary>
    public const int SemitoneWheel = BendCurve.WheelPerSemitone;

    /// <summary>The step of a Guitar Pro bend: a quarter tone, half a semitone.</summary>
    public const int QuarterToneWheel = SemitoneWheel / 2;

    /// <summary>How near the mouse must be to a point, in pixels, to pick it.</summary>
    public const double PickRadius = 6;

    private const int SlightVibratoCents = 25;
    private const int WideVibratoCents = 50;
    private const int VibratoCycleTicks = 480;
    private const int VibratoRange = 2;
    private const int QuartersPerStep = 4;
    private const int EighthToneWheel = SemitoneWheel / 4;
    private const int LeastJumpShare = 4;
    private const int RoundingWiggleWheel = 8;

    /// <summary>The curve of the note, or null when it has none (a drum hit and a grace note never have one).</summary>
    public static RollCurve? Of(Note note)
    {
        if (note.Beat.GraceType != GraceType.None || note.Beat.Voice.Bar.Staff.IsPercussion)
        {
            return null;
        }

        var performance = NotePerformances.Get(note);
        int ticks = DrawnTicks(note, performance);
        if (performance is { Wheel.Count: > 0 })
        {
            return Make(performance.Wheel, RollCurveSource.Wheel);
        }

        if (note.BendPoints is { Count: > 0 } bend)
        {
            return Make(FromBendPoints(bend, ticks, holdsFirstHeight: true), RollCurveSource.Bend);
        }

        if (note.Beat.WhammyBarPoints is { Count: > 0 } whammy)
        {
            return Make(FromBendPoints(whammy, ticks, holdsFirstHeight: false), RollCurveSource.Whammy);
        }

        var vibrato = note.Vibrato != VibratoType.None ? note.Vibrato : note.Beat.Vibrato;
        return vibrato == VibratoType.None ? null : Make(VibratoWave(vibrato, ticks), RollCurveSource.Vibrato);
    }

    /// <summary>
    /// The curve of a whole tied note, as the roll draws it: the curves of its parts one after the other, each at its own start, with the last height held
    /// over a part without one. An exact wheel on the first note is the curve of the whole tie already.
    /// </summary>
    public static RollCurve? OfTie(Note first)
    {
        var own = Of(first);
        if (first.TieDestination is null || own is { Source: RollCurveSource.Wheel })
        {
            return own;
        }

        var points = new List<PitchWheelPoint>();
        var sources = new List<RollCurveSource>();
        foreach (var part in SkipRules.TieOf(first))
        {
            int start = (int)Math.Round(part.Beat.AbsoluteDisplayStart - first.Beat.AbsoluteDisplayStart);
            if (Of(part) is { } curve)
            {
                AddPart(points, curve, start);
                sources.Add(curve.Source);
            }
            else if (points.Count > 0 && points[^1].Tick < start + (int)part.Beat.DisplayDuration)
            {
                points.Add(new PitchWheelPoint(start + (int)part.Beat.DisplayDuration, points[^1].Value));
            }
        }

        if (sources.Count == 0)
        {
            return null;
        }

        // Only waves of vibrato marks: there is no point to pick.
        var source = sources.Any(one => one != RollCurveSource.Vibrato) ? sources.First(one => one != RollCurveSource.Vibrato) : RollCurveSource.Vibrato;
        return Make(points, source);
    }

    /// <summary>Puts the curve of a later part, which starts <paramref name="start"/> ticks into the tie, after the points there are.</summary>
    private static void AddPart(List<PitchWheelPoint> points, RollCurve curve, int start)
    {
        CutAt(points, start);
        int held = points.Count > 0 ? points[^1].Value : 0;
        if (start > 0 && (points.Count == 0 || points[^1].Tick < start))
        {
            points.Add(new PitchWheelPoint(start, held));
        }

        // A vibrato mark swings round the height the note is held at.
        int lift = curve.Source == RollCurveSource.Vibrato ? held : 0;
        var later = curve.Points.Select(point => new PitchWheelPoint(start + point.Tick, point.Value + lift));
        foreach (var point in later.Where(point => points.Count == 0 || point != points[^1]).ToList())
        {
            StepBackFrom(points, point.Tick);
            points.Add(point);
        }
    }

    /// <summary>A curve longer than its part (a custom sounding length) ends where the next part starts, at the height it has there.</summary>
    private static void CutAt(List<PitchWheelPoint> points, int start)
    {
        if (points.Count == 0 || points[^1].Tick <= start)
        {
            return;
        }

        int height = ValueAt(points, start);
        points.RemoveAll(point => point.Tick >= start);
        points.Add(new PitchWheelPoint(start, height));
    }

    /// <summary>A jump to another height takes one tick: the last point moves back when the next one has its tick.</summary>
    private static void StepBackFrom(List<PitchWheelPoint> points, int tick)
    {
        if (points.Count == 0 || points[^1].Tick != tick)
        {
            return;
        }

        var last = points[^1];
        points.RemoveAt(points.Count - 1);
        if (points.Count == 0 || points[^1].Tick < tick - 1)
        {
            points.Add(last with { Tick = tick - 1 });
        }
    }

    /// <summary>How long a curve a tool writes runs: the whole tied note (the exact sound length when it has one), the same as the bend tools use.</summary>
    public static int CurveTicks(Note note, NotePerformance? performance) => Math.Max(1, performance?.LengthTicks ?? NoteLength.WrittenTicks(note));

    /// <summary>The length a bend, whammy bar or vibrato mark of the song is drawn over: the written note it stands on, without the notes tied after it.</summary>
    internal static int DrawnTicks(Note note, NotePerformance? performance) => Math.Max(1, performance?.LengthTicks ?? (int)note.Beat.DisplayDuration);

    /// <summary>The curve a note has now as wheel points, whatever its source (an exact curve, or a Guitar Pro bend or whammy bar turned into wheel points); empty when it has none or only a vibrato wave.</summary>
    public static IReadOnlyList<PitchWheelPoint> PointsOf(Note note) => Of(note) is { HasPoints: true } curve ? curve.Points : [];

    /// <summary>The words of a curve kind.</summary>
    public static string KindText(RollCurveKind kind) => kind switch
    {
        RollCurveKind.Bend => "Bend",
        RollCurveKind.BendRelease => "Bend and release",
        RollCurveKind.PreBend => "Pre-bend",
        RollCurveKind.Release => "Release",
        RollCurveKind.PreBendRelease => "Pre-bend and release",
        RollCurveKind.Vibrato => "Vibrato",
        RollCurveKind.Dip => "Dip",
        _ => "",
    };

    /// <summary>Names the curve by its points: starts bent or not, ends lower or not, swings more than once.</summary>
    public static RollCurveKind KindOf(IReadOnlyList<PitchWheelPoint> points)
    {
        if (points.Count == 0)
        {
            return RollCurveKind.Flat;
        }

        int first = points[0].Value;
        int last = points[^1].Value;
        int highest = points.Max(point => point.Value);
        int lowest = points.Min(point => point.Value);
        if (Swings(points))
        {
            return RollCurveKind.Vibrato;
        }

        if (highest <= 0)
        {
            return lowest < 0 ? RollCurveKind.Dip : RollCurveKind.Flat;
        }

        if (first > 0)
        {
            return last >= first ? RollCurveKind.PreBend : last > 0 ? RollCurveKind.PreBendRelease : RollCurveKind.Release;
        }

        return last < highest ? RollCurveKind.BendRelease : RollCurveKind.Bend;
    }

    /// <summary>
    /// Whether the curve swings as a vibrato does: it turns at least twice and is not held at the end. A bend up, down and up that stays there
    /// turns twice too and is a bend (R11-VM04-002).
    /// </summary>
    internal static bool Swings(IReadOnlyList<PitchWheelPoint> points)
    {
        var turns = TurnTicks(points);
        return turns.Count >= 2 && !IsHeldAtEnd(points, turns[^1] - turns[^2]);
    }

    /// <summary>Held at the end: the curve stays on its highest or lowest value for more than one and a half times its last swing.</summary>
    private static bool IsHeldAtEnd(IReadOnlyList<PitchWheelPoint> points, int lastSwingTicks)
    {
        const double LongestHoldInSwings = 1.5;
        int end = points[^1].Value;
        if (end != points.Max(point => point.Value) && end != points.Min(point => point.Value))
        {
            return false;
        }

        int heldFrom = points.Count - 1;
        while (heldFrom > 0 && points[heldFrom - 1].Value == end)
        {
            heldFrom--;
        }

        return points[^1].Tick - points[heldFrom].Tick > LongestHoldInSwings * lastSwingTicks;
    }

    /// <summary>The ticks where the curve turns from rising to falling or back (equal neighbours do not count).</summary>
    private static List<int> TurnTicks(IReadOnlyList<PitchWheelPoint> points)
    {
        var turns = new List<int>();
        int lastDirection = 0;
        for (int index = 1; index < points.Count; index++)
        {
            int direction = Math.Sign(points[index].Value - points[index - 1].Value);
            if (direction != 0 && lastDirection != 0 && direction != lastDirection)
            {
                turns.Add(points[index - 1].Tick);
            }

            lastDirection = direction != 0 ? direction : lastDirection;
        }

        return turns;
    }

    /// <summary>
    /// The bend under a vibrato, or empty when there is none: it must leave the note by more than an eighth tone somewhere, up (a bend) or down (a dive).
    /// </summary>
    internal static List<PitchWheelPoint> BendUnderVibrato(IReadOnlyList<PitchWheelPoint> swing)
    {
        var bend = BendUnderSwing(swing);
        // A square vibrato made before starts on its peak: that first height belongs to the swing, not to a bend.
        bool startsOnThePeak = bend.Count > 1 && swing[1].Value == swing[0].Value && swing[0].Value == swing.Max(point => point.Value);
        if (startsOnThePeak)
        {
            bend[0] = bend[0] with { Value = bend[1].Value };
        }

        return bend.Any(point => Math.Abs(point.Value) > EighthToneWheel) ? bend : [];
    }

    /// <summary>The swing alone: the curve without the bend under it.</summary>
    internal static List<PitchWheelPoint> SwingOver(IReadOnlyList<PitchWheelPoint> curve, IReadOnlyList<PitchWheelPoint> bend) =>
        [.. curve.Select(point => point with { Value = point.Value - ValueAt(bend, point.Tick) })];

    /// <summary>
    /// The bend under a swing, read where the swing itself crosses it: once in each swing, on the way from a trough up to the next peak. It does not matter
    /// whether the bend limit cut the peaks. It starts where the curve starts (a swing starts on the bend) and holds its last height to the end. Empty when
    /// the curve has fewer than two turning points.
    /// </summary>
    internal static List<PitchWheelPoint> BendUnderSwing(IReadOnlyList<PitchWheelPoint> swing)
    {
        var turns = TurningPoints(swing);
        if (turns.Count < 2)
        {
            return [];
        }

        var bend = SquareCentres(swing);
        if (bend.Count == 0)
        {
            bend = CrossingsOnTheWayUp(swing, turns);
        }

        bend.RemoveAll(point => point.Tick <= swing[0].Tick);
        bend.Insert(0, swing[0]);
        bend.Add(new PitchWheelPoint(swing[^1].Tick, bend[^1].Value));
        return bend;
    }

    /// <summary>One turning point of a curve: the middle of a flat stretch, its height, and whether it is a peak or a trough.</summary>
    private readonly record struct Turn(int Tick, int Value, bool IsPeak);

    private static List<Turn> TurningPoints(IReadOnlyList<PitchWheelPoint> curve)
    {
        var turns = new List<Turn>();
        int first = 0;
        for (int last = 0; last < curve.Count - 1; last++)
        {
            int value = curve[last].Value;
            if (curve[last + 1].Value == value)
            {
                continue;
            }

            int from = first;
            first = last + 1;
            if (from == 0)
            {
                continue;
            }

            bool isPeak = curve[from - 1].Value < value && curve[last + 1].Value < value;
            bool isTrough = curve[from - 1].Value > value && curve[last + 1].Value > value;
            if (isPeak || isTrough)
            {
                turns.Add(new Turn((curve[from].Tick + curve[last].Tick) / 2, value, isPeak));
            }
        }

        DropRoundingWiggles(turns);
        return turns;
    }

    /// <summary>
    /// Takes out a peak and a trough that hardly differ: on a falling bend the last tick of a saw's swing drops by a unit, and that is no swing.
    /// </summary>
    private static void DropRoundingWiggles(List<Turn> turns)
    {
        int index = turns.Count - 1;
        while (index > 0)
        {
            bool isWiggle = Math.Abs(turns[index].Value - turns[index - 1].Value) <= RoundingWiggleWheel;
            if (!isWiggle)
            {
                index--;
                continue;
            }

            turns.RemoveRange(index - 1, 2);
            index -= 2;
        }
    }

    /// <summary>A square swing jumps over the bend and has a point on it: one tick after the lower level and one tick before the upper one.</summary>
    private static List<PitchWheelPoint> SquareCentres(IReadOnlyList<PitchWheelPoint> swing)
    {
        // A smooth swing hardly moves in two ticks; a square jumps by much of the curve's height.
        int leastJump = (swing.Max(point => point.Value) - swing.Min(point => point.Value)) / LeastJumpShare;
        var centres = new List<PitchWheelPoint>();
        for (int index = 1; index < swing.Count - 1; index++)
        {
            var (before, point, after) = (swing[index - 1], swing[index], swing[index + 1]);
            bool isOneTickApart = point.Tick - before.Tick == 1 && after.Tick - point.Tick == 1;
            bool isOnTheWayUp = before.Value <= point.Value && point.Value <= after.Value && after.Value - before.Value > leastJump;
            if (isOneTickApart && isOnTheWayUp)
            {
                centres.Add(point);
            }
        }

        return centres;
    }

    /// <summary>
    /// The point nearest to the middle tick of each trough and the peak after it (a fading swing moves its turns, so the middle can fall just past the crossing). A square written without centre points jumps there, so its bend is
    /// the middle of the two heights.
    /// </summary>
    private static List<PitchWheelPoint> CrossingsOnTheWayUp(IReadOnlyList<PitchWheelPoint> swing, List<Turn> turns)
    {
        var crossings = new List<PitchWheelPoint>();
        for (int index = 1; index < turns.Count; index++)
        {
            var (trough, peak) = (turns[index - 1], turns[index]);
            if (trough.IsPeak || !peak.IsPeak)
            {
                continue;
            }

            int middle = (trough.Tick + peak.Tick) / 2;
            bool jumps = JumpsBetween(swing, trough, peak);
            crossings.Add(jumps ? new PitchWheelPoint(middle, (trough.Value + peak.Value) / 2) : swing.OrderBy(point => Math.Abs(point.Tick - middle)).First());
        }

        return crossings;
    }

    private static bool JumpsBetween(IReadOnlyList<PitchWheelPoint> swing, Turn trough, Turn peak) =>
        swing.Zip(swing.Skip(1)).Any(step => step.First.Tick >= trough.Tick && step.Second.Tick <= peak.Tick
            && step.Second.Tick - step.First.Tick == 1 && step.Second.Value - step.First.Value > (peak.Value - trough.Value) / 2);

    /// <summary>Snaps a wheel value to a quarter tone (as Guitar Pro bends), or to a whole semitone.</summary>
    public static int SnapWheel(double wheel, bool toSemitones)
    {
        int step = toSemitones ? SemitoneWheel : QuarterToneWheel;
        return (int)Math.Round(wheel / step, MidpointRounding.AwayFromZero) * step;
    }

    /// <summary>The value of a curve at a tick, in a straight line between its points: 0 before the first point, the last value after the last, 0 for no points.</summary>
    public static int ValueAt(IReadOnlyList<PitchWheelPoint> points, int tick)
    {
        if (points.Count == 0 || tick <= points[0].Tick)
        {
            return points.Count == 0 ? 0 : points[0].Value;
        }

        for (int index = 1; index < points.Count; index++)
        {
            var (before, after) = (points[index - 1], points[index]);
            if (tick <= after.Tick)
            {
                double share = (double)(tick - before.Tick) / (after.Tick - before.Tick);
                return (int)Math.Round(before.Value + ((after.Value - before.Value) * share), MidpointRounding.AwayFromZero);
            }
        }

        return points[^1].Value;
    }

    /// <summary>
    /// The part of a curve from tick <paramref name="from"/> for <paramref name="ticks"/> ticks, counted from the part's start: what a note that is
    /// made shorter or cut keeps. The speed stays as it was; where the part starts or ends inside the curve it gets a point with the curve's value there.
    /// </summary>
    public static List<PitchWheelPoint> Part(IReadOnlyList<PitchWheelPoint> points, int from, int ticks)
    {
        // Past the last point the wheel is back in the centre.
        bool isPastTheCurve = points.Count == 0 || (from > 0 && from >= points[^1].Tick);
        if (isPastTheCurve)
        {
            return [];
        }

        int end = from + ticks;
        var part = points.Where(point => point.Tick >= from && point.Tick <= end).Select(point => point with { Tick = point.Tick - from }).ToList();
        if (from > points[0].Tick && (part.Count == 0 || part[0].Tick > 0))
        {
            part.Insert(0, new PitchWheelPoint(0, ValueAt(points, from)));
        }

        bool goesOn = points[^1].Tick > end && end > points[0].Tick;
        if (goesOn && (part.Count == 0 || part[^1].Tick < ticks))
        {
            part.Add(new PitchWheelPoint(ticks, ValueAt(points, end)));
        }

        return part;
    }

    /// <summary>
    /// Keeps the part of the note's Guitar Pro bend, which was drawn over <paramref name="oldTicks"/>, from <paramref name="from"/> on for
    /// <paramref name="ticks"/>: it starts and ends at the height the bend has there. A part without any height has no bend.
    /// </summary>
    public static void CutBend(Note note, int ticks, int oldTicks, int from = 0)
    {
        if (note.BendPoints is not { Count: > 0 } bend || (from == 0 && ticks >= oldTicks))
        {
            return;
        }

        var points = bend.Select(point => new PitchWheelPoint(
            (int)Math.Round(point.Offset * oldTicks / BendPoint.MaxPosition), (int)Math.Round(point.Value * QuarterToneWheel))).ToList();
        int end = from + ticks;
        var part = points.Where(point => point.Tick > from && point.Tick < end).Select(point => point with { Tick = point.Tick - from }).ToList();
        part.Insert(0, new PitchWheelPoint(0, ValueAt(points, from)));
        part.Add(new PitchWheelPoint(ticks, ValueAt(points, end)));
        if (part.All(point => point.Value == 0))
        {
            RemoveBend(note);
            return;
        }

        note.BendPoints = part
            .Select(point => new BendPoint(Math.Round((double)point.Tick * BendPoint.MaxPosition / ticks), Math.Round((double)point.Value / QuarterToneWheel)))
            .ToList();
        note.BendType = BendType.Custom;
    }

    private static void RemoveBend(Note note)
    {
        note.BendType = BendType.None;
        note.BendPoints = null;
        note.BendOrigin = null;
        note.IsContinuedBend = false;
        note.MaxBendPoint = null;
    }

    /// <summary>The curve stretched or squeezed from a note <paramref name="fromTicks"/> long to one <paramref name="toTicks"/> long: every tick scales, the values stay; points that land on the same tick keep the last.</summary>
    public static List<PitchWheelPoint> Stretch(IReadOnlyList<PitchWheelPoint> points, int fromTicks, int toTicks)
    {
        var stretched = new List<PitchWheelPoint>();
        foreach (var point in points)
        {
            int tick = (int)Math.Clamp((long)point.Tick * toTicks / Math.Max(1, fromTicks), 0, toTicks);
            var scaled = point with { Tick = tick };
            if (stretched.Count > 0 && stretched[^1].Tick == tick)
            {
                stretched[^1] = scaled;
                continue;
            }

            stretched.Add(scaled);
        }

        return stretched;
    }

    /// <summary>The wheel value (not snapped) of a y in the roll for a note: how far the pointer is above or below the middle of the note's row.</summary>
    public static double WheelAt(RollViewport view, RollNote note, double y) => (RowMiddle(view, note) - y) / view.RowHeight * SemitoneWheel;

    /// <summary>The pixel place of a curve point: its tick along the note, its value up or down from the middle of the note's row.</summary>
    public static (double X, double Y) PlaceOf(RollViewport view, RollNote note, PitchWheelPoint point) =>
        (view.XOf(note.Start + point.Tick), RowMiddle(view, note) - ((double)point.Value / SemitoneWheel * view.RowHeight));

    /// <summary>The curve point nearest to the pixel within <see cref="PickRadius"/>, among the curves of the edited voice; null on a drum staff, with the points hidden, with the rows folded to a scale, or when none is near.</summary>
    public static RollCurveHit? PointAt(RollModel model, RollViewport view, double x, double y)
    {
        // A folded row is not one semitone high (and rows of other pitches are hidden), so a point's height cannot be turned into a wheel value; unfold to edit points.
        if (view.DrumRows is not null || view.Fold is not null || !view.ShowCurvePoints)
        {
            return null;
        }

        RollCurveHit? best = null;
        double bestDistance = PickRadius;
        var notes = model.NotesIn(view.TickAt(x - PickRadius), view.TickAt(x + PickRadius) + 1, 0, RollViewport.MaxPitch);
        foreach (var note in notes.Where(note => !note.IsFaint && note.Curve is { HasPoints: true }))
        {
            var points = view.CurvePreview is { } preview && preview.Item == note.Item ? preview.Points : note.Curve!.Points;
            for (int index = 0; index < points.Count; index++)
            {
                var (pointX, pointY) = PlaceOf(view, note, points[index]);
                double distance = Math.Sqrt(Math.Pow(pointX - x, 2) + Math.Pow(pointY - y, 2));
                if (distance <= bestDistance)
                {
                    best = new RollCurveHit(note, index);
                    bestDistance = distance;
                }
            }
        }

        return best;
    }

    /// <summary>The label of a point (FR-F09): the pitch it reaches and how far it bends, in steps as a guitarist says it (E4 +1/2, E4 +full, E4 +1 1/2).</summary>
    public static string PointLabel(RollNote note, PitchWheelPoint point)
    {
        int reached = Math.Clamp(note.Pitch + (int)Math.Round((double)point.Value / SemitoneWheel, MidpointRounding.AwayFromZero), 0, RollViewport.MaxPitch);
        string bend = BendText(point.Value);
        return bend.Length == 0 ? NoteNames.ToName(reached) : $"{NoteNames.ToName(reached)} {bend}";
    }

    /// <summary>The pitch a point sounds at, to the nearest semitone (what a drag plays, FR-C25).</summary>
    public static int PitchReached(RollNote note, int wheel) =>
        Math.Clamp(note.Pitch + (int)Math.Round((double)wheel / SemitoneWheel, MidpointRounding.AwayFromZero), 0, RollViewport.MaxPitch);

    /// <summary>How far a wheel value bends, in the steps of a guitar: "+1/2" is a semitone, "+full" a whole tone, "+1 1/2" three semitones; "" for no bend. A value between the steps is written in semitones ("+0.3 st").</summary>
    public static string BendText(int wheel)
    {
        if (wheel == 0)
        {
            return "";
        }

        string sign = wheel > 0 ? "+" : "-";
        int magnitude = Math.Abs(wheel);
        if (magnitude % QuarterToneWheel != 0)
        {
            return sign + ((double)magnitude / SemitoneWheel).ToString("0.##", CultureInfo.InvariantCulture) + " st";
        }

        return sign + StepsText(magnitude / QuarterToneWheel);
    }

    /// <summary>"1 semitone" or "2 semitones".</summary>
    public static string Semitones(int count) => Counts.Of(count, "semitone");

    /// <summary>A bend of this many quarters of a step (a step is a whole tone) as a guitarist says it: 1/4, 1/2, 3/4, full, 1 1/4, 1 1/2, 2.</summary>
    private static string StepsText(int quarters)
    {
        if (quarters == QuartersPerStep)
        {
            return "full";
        }

        int wholeSteps = quarters / QuartersPerStep;
        string fraction = (quarters % QuartersPerStep) switch
        {
            1 => "1/4",
            2 => "1/2",
            3 => "3/4",
            _ => "",
        };
        if (wholeSteps == 0)
        {
            return fraction;
        }

        string whole = wholeSteps.ToString(CultureInfo.InvariantCulture);
        return fraction.Length == 0 ? whole : $"{whole} {fraction}";
    }

    private static double RowMiddle(RollViewport view, RollNote note) => view.YOf(note.Pitch) + (view.RowHeight / 2);

    private static RollCurve? Make(IReadOnlyList<PitchWheelPoint> points, RollCurveSource source) =>
        points.Count == 0 ? null : new RollCurve(points, KindOf(points), source);

    /// <summary>
    /// A Guitar Pro bend or whammy bar as wheel points: its position 0 to 60 along the note's length, its value in quarter tones (half a semitone, 256 wheel units). When its first
    /// point is later than the note start, a bend holds that height from the start (a held pre-bend) and a whammy bar starts at the note's pitch.
    /// </summary>
    private static List<PitchWheelPoint> FromBendPoints(IEnumerable<BendPoint> bend, int noteTicks, bool holdsFirstHeight)
    {
        var points = new List<PitchWheelPoint>();
        foreach (var point in bend)
        {
            int tick = (int)Math.Clamp(Math.Round(point.Offset / BendPoint.MaxPosition * noteTicks), 0, noteTicks);
            int value = (int)Math.Clamp(Math.Round(point.Value * QuarterToneWheel), NotePerformance.MinWheel, NotePerformance.MaxWheel);
            if (points.Count == 0 && tick > 0)
            {
                points.Add(new PitchWheelPoint(0, holdsFirstHeight ? value : 0));
            }

            if (points.Count > 0 && points[^1].Tick == tick)
            {
                points[^1] = new PitchWheelPoint(tick, value);
                continue;
            }

            points.Add(new PitchWheelPoint(tick, value));
        }

        return points;
    }

    /// <summary>The wave a Guitar Pro vibrato mark stands for: a sine around the note's pitch, small for a slight vibrato and bigger for a wide one.</summary>
    private static IReadOnlyList<PitchWheelPoint> VibratoWave(VibratoType vibrato, int noteTicks)
    {
        int cents = vibrato == VibratoType.Wide ? WideVibratoCents : SlightVibratoCents;
        var settings = new BendSettings(BendDirection.Both, VibratoRange, cents, BendShape.Sine, VibratoCycleTicks);
        return BendCurve.Points(settings, noteTicks);
    }
}
