using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// What the roll's commands that give the selected notes a new pitch curve share (FR-F15, F17, F19, G01, G02, G03). The curve of each note is made by the
/// subclass from the note's own length and the curve it has now, and written as the note's exact MIDI wheel (<see cref="NotePerformances"/>): a MIDI save keeps
/// it, a Guitar Pro save rounds it to a bend or a vibrato and warns once. Pitch, string and rhythm are never touched, so no beat can be skipped. A tied note
/// counts as the first note of its tie, a grace note has no curve, and a drum hit is refused (it has no pitch curve). A note that has the curve already is
/// left alone. Undo puts every note's earlier values back.
/// </summary>
public abstract class RollCurveCommand(IReadOnlyList<SelectedItem> items) : IEditCommand
{
    /// <summary>The sentence for a drum hit: the roll's curve commands are greyed out on a drum staff.</summary>
    public const string DrumRefusal = "A drum hit has no pitch curve.";

    private readonly CurveChanges changes = new();

    public abstract string Description { get; }

    /// <summary>The sentence for a run where no note gets a different curve.</summary>
    protected abstract string NothingChangesSentence { get; }

    /// <summary>The sentence about the settings when they cannot be used ("" when they are good).</summary>
    protected virtual string SettingsProblem => "";

    /// <summary>The new curve of a note <paramref name="curveTicks"/> long, or null to leave the note as it is. <paramref name="current"/> is the curve it has now (empty when none).</summary>
    protected abstract IReadOnlyList<PitchWheelPoint>? CurveFor(Note note, int curveTicks, IReadOnlyList<PitchWheelPoint> current);

    /// <summary>"" when every point lies inside the limit, else the sentence that names the limit: a curve is never cut to fit (E2-0038).</summary>
    protected static string OverLimit(IEnumerable<PitchWheelPoint> points, RollCurveLimit limit) =>
        points.All(point => limit.Allows(point.Value)) ? "" : limit.Sentence;

    /// <summary>The bend under the swing of the curve <see cref="CurveFor"/> makes, when the command knows it; null to work it out from the swing.</summary>
    protected virtual IReadOnlyList<PitchWheelPoint>? BendUnder(IReadOnlyList<PitchWheelPoint> current) => null;

    public EditResult Apply(Score score)
    {
        if (SettingsProblem.Length > 0)
        {
            return EditResult.Refused(SettingsProblem);
        }

        string problem = VelocityNotes.Collect(score, items, out var notes);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        if (notes.Any(note => note.Beat.Voice.Bar.Staff.IsPercussion))
        {
            return EditResult.Refused(DrumRefusal);
        }

        changes.Clear();
        foreach (var note in notes.Where(note => note.Beat.GraceType == GraceType.None))
        {
            WriteCurve(note);
        }

        return changes.Any ? changes.Done() : EditResult.Refused(NothingChangesSentence);
    }

    public void Undo(Score score) => changes.Undo();

    private void WriteCurve(Note note)
    {
        var now = NotePerformances.Get(note) ?? new NotePerformance();
        var current = RollCurves.PointsOf(note);
        var curve = CurveFor(note, RollCurves.CurveTicks(note, now), current);
        if (curve is null || now.Wheel.SequenceEqual(curve))
        {
            return;
        }

        changes.Write(note, now with { PitchWheel = curve }, BendUnder(current));
    }
}

/// <summary>The curve one note's curve was copied from (FR-F15): its points and how long the note was, so a paste onto a longer or shorter note stretches it.</summary>
public sealed record RollCopiedCurve(IReadOnlyList<PitchWheelPoint> Points, int Ticks);

/// <summary>The one curve the roll has copied (FR-F15). It lives as long as the program runs; pasting does not empty it, so it can go on many notes.</summary>
public static class RollCurveClipboard
{
    /// <summary>The copied curve, or null when none was copied.</summary>
    public static RollCopiedCurve? Held { get; private set; }

    public static void Hold(IReadOnlyList<PitchWheelPoint> points, int ticks) => Held = new RollCopiedCurve(points, ticks);

    public static void Clear() => Held = null;
}

/// <summary>
/// Paste a copied curve onto the selected notes (FR-F15): each note gets the curve stretched or squeezed to its own length, so the same shape fits a quarter and
/// a half note. A note that has this curve already is left alone.
/// </summary>
public sealed class RollCurvePasteCommand(IReadOnlyList<SelectedItem> items, RollCopiedCurve copied, RollCurveLimit limit) : RollCurveCommand(items)
{
    /// <summary>"" when the copied curve keeps to the limit, else the sentence that refuses the paste.</summary>
    public static string LimitProblem(RollCopiedCurve copied, RollCurveLimit limit) => OverLimit(copied.Points, limit);

    public override string Description => "Paste a curve";

    protected override string NothingChangesSentence => "The selected notes have this curve already.";

    protected override string SettingsProblem =>
        copied.Points.Count == 0 || copied.Ticks <= 0 ? "There is no copied curve to paste." : LimitProblem(copied, limit);

    protected override IReadOnlyList<PitchWheelPoint>? CurveFor(Note note, int curveTicks, IReadOnlyList<PitchWheelPoint> current) =>
        RollCurves.Stretch(copied.Points, copied.Ticks, curveTicks);
}

/// <summary>Which end of the note a ramp is at (FR-F17).</summary>
public enum RollRampEnd
{
    /// <summary>A glide up into the note from a semitone below.</summary>
    Start,

    /// <summary>A glide down out of the note to a semitone below.</summary>
    End,
}

/// <summary>
/// Ramp note (FR-F17): a pitch glide of a semitone at the start of each selected note (it rises into the note's own pitch) or at its end (it falls
/// away from it), straight or slow or fast to start. The glide lasts half the note, at most an eighth note. It is added to the curve the note has: the two are
/// summed and kept inside the bend limit (FR-F12), or as far as the curve went already.
/// </summary>
public sealed class RollCurveRampCommand(IReadOnlyList<SelectedItem> items, RollRampEnd end, RampCurve shape, RollCurveLimit limit) : RollCurveCommand(items)
{
    private const int GlideSteps = 4;
    private const int MostGlideTicks = 480;
    private const int ShortestGlideTicks = GlideSteps;

    public override string Description => end == RollRampEnd.Start ? "Ramp into a note" : "Ramp out of a note";

    // A glide that the limit clamps flat (Bend down at 0) is refused with the limit's sentence, not written as a flat curve.
    protected override string NothingChangesSentence => limit.DownSemitones == 0 ? limit.Sentence : "The selected notes are too short for a ramp, or have this ramp already.";

    protected override IReadOnlyList<PitchWheelPoint>? CurveFor(Note note, int curveTicks, IReadOnlyList<PitchWheelPoint> current)
    {
        int glideTicks = Math.Min(MostGlideTicks, curveTicks / 2);
        if (glideTicks < ShortestGlideTicks)
        {
            return null;
        }

        var glide = Glide(curveTicks, glideTicks);
        if (glide.All(point => limit.Clamp(point.Value) == 0))
        {
            return null;
        }

        var (glideStart, glideEnd) = end == RollRampEnd.Start ? (0, glideTicks) : (curveTicks - glideTicks, curveTicks);
        if (HasAlready(current, glide, glideStart, glideEnd))
        {
            return null;
        }

        var ticks = current.Select(point => point.Tick).Concat(glide.Select(point => point.Tick)).Append(0).Append(curveTicks).Distinct().Order();
        return [.. ticks.Select(tick => new PitchWheelPoint(tick, Glided(current, glide, tick)))];
    }

    /// <summary>True when the curve under the glide is the glide alone: the note has this ramp, so a second one is not piled on it (R6-G15-004).</summary>
    private bool HasAlready(IReadOnlyList<PitchWheelPoint> current, IReadOnlyList<PitchWheelPoint> glide, int from, int to)
    {
        var there = current.Where(point => point.Tick >= from && point.Tick <= to).Select(point => (point.Tick, point.Value));
        var alone = glide.Where(point => point.Tick >= from && point.Tick <= to).Select(point => (point.Tick, Value: limit.Clamp(point.Value)));
        return there.SequenceEqual(alone);
    }

    /// <summary>The curve with the glide on it at a tick; the limit holds back the glide, never the curve the note has.</summary>
    private int Glided(IReadOnlyList<PitchWheelPoint> current, IReadOnlyList<PitchWheelPoint> glide, int tick)
    {
        int under = RollCurves.ValueAt(current, tick);
        return limit.ClampAround(under + RollCurves.ValueAt(glide, tick), under);
    }

    /// <summary>The glide alone: from a semitone below to the note's pitch at the start, or from the note's pitch to a semitone below at the end; flat (0) over the rest of the note.</summary>
    private List<PitchWheelPoint> Glide(int curveTicks, int glideTicks)
    {
        var steps = Enumerable.Range(0, GlideSteps + 1).ToList();
        if (end == RollRampEnd.Start)
        {
            var rise = steps.Select(step => new PitchWheelPoint(glideTicks * step / GlideSteps, -(int)Math.Round(RollCurves.SemitoneWheel * (1 - Along(step))))).ToList();
            rise.Add(new PitchWheelPoint(curveTicks, 0));
            return rise;
        }

        int glideStart = curveTicks - glideTicks;
        var fall = steps.Select(step => new PitchWheelPoint(glideStart + (glideTicks * step / GlideSteps), -(int)Math.Round(RollCurves.SemitoneWheel * Along(step)))).ToList();
        fall.Insert(0, new PitchWheelPoint(0, 0));
        return fall;
    }

    /// <summary>How far along the glide (0 to 1) a step is, by the shape.</summary>
    private double Along(int step) => VelocityNotes.Shape(shape, (double)step / GlideSteps);
}

/// <summary>
/// Apply a saved bend preset to the selected notes (FR-F19): each note gets the curve of the preset's settings (<see cref="BendCurve"/>) over its own length,
/// the same as the Bend and vibrato tool gives it, but never on a drum hit.
/// </summary>
public sealed class RollBendPresetCommand(IReadOnlyList<SelectedItem> items, BendSettings settings, RollCurveLimit limit) : RollCurveCommand(items)
{
    /// <summary>Long enough for one whole cycle of the longest preset after its longest delay, so no point of the shape is cut off.</summary>
    private const int WholeShapeTicks = BendSettings.LongestCycle * 10;

    /// <summary>"" when the preset's curve keeps to the limit, else the sentence that refuses it.</summary>
    public static string LimitProblem(BendSettings settings, RollCurveLimit limit) => OverLimit(BendCurve.Points(settings, WholeShapeTicks), limit);

    public override string Description => "Bend preset";

    protected override string NothingChangesSentence => "The selected notes have this bend already.";

    protected override string SettingsProblem => settings.Problem() is { Length: > 0 } problem ? problem : LimitProblem(settings, limit);

    protected override IReadOnlyList<PitchWheelPoint>? CurveFor(Note note, int curveTicks, IReadOnlyList<PitchWheelPoint> current) => BendCurve.Points(settings, curveTicks);
}
