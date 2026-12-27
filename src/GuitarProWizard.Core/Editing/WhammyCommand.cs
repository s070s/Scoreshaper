using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// One whammy bar shape of the Whammy bar dialog, as the points of a curve over the beat (position 0 to 60, height in quarter tones: 4 is a whole tone). The height
/// is how far the bar goes from the pitch, down (negative) or up (positive).
/// </summary>
public sealed record WhammyKind(string Name, Func<int, IReadOnlyList<(int Offset, int Value)>> Points, bool IsCustom = false)
{
    public const int EndOffset = 60;
    public const string CustomName = "Custom curve";
    private const int QuickOffset = 15;
    private const int MiddleOffset = 30;

    /// <summary>Goes from the pitch to the height over the whole beat and stays there.</summary>
    public static readonly WhammyKind Dive = new("Dive", height => [(0, 0), (EndOffset, height)]);

    /// <summary>Goes to the height and back to the pitch.</summary>
    public static readonly WhammyKind Dip = new("Dip", height => [(0, 0), (MiddleOffset, height), (EndOffset, 0)]);

    /// <summary>Starts at the height and comes back to the pitch over the whole beat.</summary>
    public static readonly WhammyKind Rise = new("Rise", height => [(0, height), (EndOffset, 0)]);

    /// <summary>Starts at the height and comes up to the pitch quickly, then holds it.</summary>
    public static readonly WhammyKind Scoop = new("Scoop", height => [(0, height), (QuickOffset, 0), (EndOffset, 0)]);

    /// <summary>A dip below the pitch with no return: goes to the height quickly and stays there (a slackened string).</summary>
    public static readonly WhammyKind Slack = new("Slack", height => [(0, 0), (QuickOffset, height), (EndOffset, height)]);

    /// <summary>Holds the height the whammy bar of the beat before it ended at (also from the last beat of the bar before); the height is taken from there, not chosen.</summary>
    public static readonly WhammyKind Continue = new("Continue", height => [(0, height), (EndOffset, height)]);

    public static readonly IReadOnlyList<WhammyKind> All = [Dive, Dip, Rise, Scoop, Slack, Continue];

    /// <summary>A curve drawn on the whammy graph, written as it is (its heights come from its points, not from a chosen height).</summary>
    public static WhammyKind Custom(IReadOnlyList<(int Offset, int Value)> points) => new(CustomName, _ => points, IsCustom: true);

    /// <summary>
    /// "" when the points are a curve of the graph that a Guitar Pro file keeps whole, else the sentence that says why not: at least two points, in order, on the graph's
    /// grid (12 steps across, quarter tones up and down, also beyond what the window offers for a new move), not flat, at most four points with the two middle ones of a four-point curve at one height (alphaTab's writer drops a longer curve), and not with every middle
    /// point strictly between the start and end heights (the writer turns that into a straight line from the start to the end). A middle point at the start's or end's height is kept.
    /// </summary>
    public static string Problem(IReadOnlyList<(int Offset, int Value)> curve)
    {
        bool isOnGrid = curve.All(point => point.Offset is >= 0 and <= EndOffset && point.Offset % BendGraph.OffsetPerStep == 0 && Math.Abs(point.Value) <= WhammySettings.MostCurveQuarters);
        bool isInOrder = Enumerable.Range(1, Math.Max(0, curve.Count - 1)).All(index => curve[index].Offset > curve[index - 1].Offset);
        if (curve.Count < 2 || !isOnGrid || !isInOrder)
        {
            return "The whammy curve needs at least two points, in order, on the grid.";
        }

        bool isKept = curve.Count <= BendGraph.MostPoints && (curve.Count < BendGraph.MostPoints || curve[1].Value == curve[2].Value);
        if (!isKept)
        {
            return "A Guitar Pro file keeps a whammy curve of at most four points, with the two middle ones at one height.";
        }

        int lowEnd = Math.Min(curve[0].Value, curve[^1].Value);
        int highEnd = Math.Max(curve[0].Value, curve[^1].Value);
        if (curve.Count > 2 && curve.Skip(1).SkipLast(1).All(point => point.Value > lowEnd && point.Value < highEnd))
        {
            return "ScoreShaper plays and saves such a whammy curve as a straight line: take the middle points off, or move one above or below both ends.";
        }

        return curve.All(point => point.Value == 0) ? "The whammy curve is flat: move a point, or use None." : "";
    }
}

/// <summary>What the Whammy bar dialog asks: the shape and its height in quarter tones, or no shape to take the whammy bar off.</summary>
public sealed record WhammySettings(WhammyKind? Kind, int Quarters)
{
    public const int LowestQuarters = -12;
    public const int HighestQuarters = 4;

    /// <summary>How far a curve may go up or down: songs hold moves far beyond what the window offers for a new one.</summary>
    public const int MostCurveQuarters = 32;

    /// <summary>What the dialog starts with: a dive down one whole tone.</summary>
    public static readonly WhammySettings Default = new(WhammyKind.Dive, -4);

    /// <summary>The settings of a curve drawn on the graph (its height is the farthest it goes from the pitch).</summary>
    public static WhammySettings ForCurve(IReadOnlyList<(int Offset, int Value)> points) => new(WhammyKind.Custom(points), points.MaxBy(point => Math.Abs(point.Value)).Value);
}

/// <summary>
/// Whammy bar (the Whammy bar dialog): the beat of each selected note gets one whammy bar curve over its whole length, so a chord takes it together, or loses its
/// whammy bar. The curve is the song's own beat setting, so a Guitar Pro save keeps it and the roll draws it. A drum beat and a beat of a track without strings
/// are skipped and named. Continue holds the height the beat before it (also the last beat of the bar before) ends at; a beat with no such whammy bar is skipped and named.
/// One undo step.
/// </summary>
public sealed class WhammyCommand(IReadOnlyList<SelectedItem> items, WhammySettings settings) : NoteEffectCommand(items)
{
    // The height each planned beat ends at, for a Continue on the beats behind it: the song has it only after the writing.
    private readonly Dictionary<Beat, double> plannedEnds = [];

    protected override bool FollowsSongOrder => true;

    public override EditResult Apply(Score score)
    {
        plannedEnds.Clear();
        return base.Apply(score);
    }

    public override string Description => settings.Kind is null ? "Remove whammy bar" : "Add whammy bar";

    protected override string NothingChangesSentence => settings.Kind is null ? "The selected notes have no whammy bar." : "The selected notes have this whammy bar already.";

    protected override string SettingsProblem => settings.Kind switch
    {
        null => "",
        { IsCustom: true } custom => WhammyKind.Problem(custom.Points(settings.Quarters)),
        _ when settings.Kind == WhammyKind.Continue => "",
        _ => settings.Quarters is >= WhammySettings.LowestQuarters and <= WhammySettings.HighestQuarters && settings.Quarters != 0 ? "" : "The whammy bar goes from 3 tones down to 1 tone up.",
    };

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        var staff = beat.Voice.Bar.Staff;
        if (staff.IsPercussion || !staff.IsStringed)
        {
            return EffectPlan.Skip;
        }

        if (NewPoints(beat) is not { } points)
        {
            return IsPlain(beat) ? EffectPlan.Already : EffectPlan.Write;
        }

        if (points.Count > 0)
        {
            plannedEnds[beat] = points[^1].Value;
        }

        return points.Count == 0 ? EffectPlan.Skip : IsAsAsked(beat, points) ? EffectPlan.Already : EffectPlan.Write;
    }

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes) =>
        beat.Voice.Bar.Staff is { IsPercussion: false, IsStringed: true } ? SkipReason.NoWhammyBefore : SkipRules.PitchReasonFor(beat, chosen: notes);

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        var points = NewPoints(beat);
        Clear(beat);
        foreach (var (offset, value) in points ?? [])
        {
            beat.AddWhammyBarPoint(new BendPoint(offset, value));
        }
    }

    /// <summary>Takes the whammy bar off a beat, with the values alphaTab works out from its points.</summary>
    internal static void Clear(Beat beat)
    {
        beat.WhammyBarType = WhammyType.None;
        beat.WhammyBarPoints?.Clear();
        beat.MaxWhammyPoint = null;
        beat.MinWhammyPoint = null;
        beat.IsContinuedWhammy = false;
    }

    /// <summary>The curve this beat is to get: null for None; empty for Continue when no whammy bar before the beat ends away from the pitch.</summary>
    private IReadOnlyList<(int Offset, int Value)>? NewPoints(Beat beat)
    {
        if (settings.Kind is null)
        {
            return null;
        }

        if (settings.Kind != WhammyKind.Continue)
        {
            return settings.Kind.Points(settings.Quarters);
        }

        double? endHeight = EndHeightBefore(beat);
        return endHeight is null or 0 ? [] : settings.Kind.Points((int)endHeight.Value);
    }

    /// <summary>The height the whammy bar of the nearest beat before this one (also in the bar before) ends at; null when that beat has none.</summary>
    private double? EndHeightBefore(Beat beat)
    {
        var before = beat.PreviousBeat;
        while (before is { GraceType: not GraceType.None })
        {
            before = before.PreviousBeat;
        }

        if (before is not null && plannedEnds.TryGetValue(before, out double planned))
        {
            return planned;
        }

        return before?.WhammyBarPoints is { Count: > 0 } points ? points[^1].Value : null;
    }

    private static bool IsPlain(Beat beat) => (beat.WhammyBarPoints?.Count ?? 0) == 0 && beat.WhammyBarType == WhammyType.None;

    /// <summary>The beat's curve is read as the window reads it, so OK without a change leaves a move alone whose places are not on the graph's steps.</summary>
    private static bool IsAsAsked(Beat beat, IReadOnlyList<(int Offset, int Value)> want) =>
        beat.WhammyBarPoints is { Count: >= 2 } && WhammyTool.ReadCurve(beat).SequenceEqual(want);
}
