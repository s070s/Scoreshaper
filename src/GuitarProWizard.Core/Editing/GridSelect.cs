using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>The distance between the grid points: the beat of the bar's time signature, or a fixed subdivision.</summary>
public enum GridUnit
{
    Beat,
    Eighth,
    Sixteenth,
    EighthTriplet,
    SixteenthTriplet,
}

/// <summary>Which of the grid points count: the first, third ... (as people count) or the second, fourth ...</summary>
public enum GridParity
{
    Odd,
    Even,
}

/// <summary>
/// Select on Odd/Even Beats: picks the notes (or rests) that sit on the odd or the even points of a grid, counted from the start of each bar
/// (so the first point of every bar is odd, whatever the bar before it did). It uses the grid rule of <see cref="NoteFilter"/>. Choices where the task left room:
/// - Beat is the note value of the time signature's lower number (4/4 = a quarter, 6/8 = an eighth, 3840 divided by it in ticks); each bar uses its own.
/// - A beat counts when it starts on a grid point; a beat between two points is never picked, odd or even.
/// - Range: the selected notes and beats (a selected note is that note only); with nothing selected, the active track.
/// </summary>
public static class GridSelect
{
    private const int WholeNoteTicks = 3840;
    private const int EighthTicks = 480;
    private const int SixteenthTicks = 240;
    private const int EighthTripletTicks = 320;
    private const int SixteenthTripletTicks = 160;

    /// <summary>The distance between grid points in ticks for a bar in the given time signature (the lower number, 1 or more).</summary>
    public static int TicksOf(GridUnit unit, int timeSignatureDenominator) => unit switch
    {
        GridUnit.Eighth => EighthTicks,
        GridUnit.Sixteenth => SixteenthTicks,
        GridUnit.EighthTriplet => EighthTripletTicks,
        GridUnit.SixteenthTriplet => SixteenthTripletTicks,
        _ => WholeNoteTicks / Math.Max(1, timeSignatureDenominator),
    };

    /// <summary>The notes or rests on the odd (or even) grid points, in song order.</summary>
    public static IReadOnlyList<SelectedItem> Find(Score score, Selection selection, int activeTrack, GridUnit unit, GridParity parity, NoteFilterTarget target) =>
        Points(score, selection, activeTrack, unit, target, 2, parity == GridParity.Odd ? 0 : 1);

    /// <summary>Every note or rest on the grid points whose number from the bar start leaves <paramref name="offset"/> when divided by <paramref name="step"/> (step 1 = all points).</summary>
    private static List<SelectedItem> Points(Score score, Selection selection, int activeTrack, GridUnit unit, NoteFilterTarget target, int step, int offset)
    {
        bool isSelectionRange = !selection.IsEmpty;
        var found = new List<SelectedItem>();

        // Bars with another time signature have another beat, so the beat grid runs once per beat length and keeps the bars that have it.
        var bars = score.MasterBars.Select(bar => (int)bar.TimeSignatureDenominator).Distinct().ToList();
        foreach (int denominator in unit == GridUnit.Beat ? bars : [bars.FirstOrDefault(4)])
        {
            int gridTicks = TicksOf(unit, denominator);
            var filter = new NoteFilter { Target = target, GridTicks = gridTicks, GridStep = step, GridOffset = offset };
            found.AddRange(filter.Find(score, isSelectionRange ? selection : null).Where(item =>
                (isSelectionRange || item.Position.Track == activeTrack)
                && (unit != GridUnit.Beat || TicksOf(unit, (int)score.MasterBars[item.Position.Bar].TimeSignatureDenominator) == gridTicks)));
        }

        var sorted = found
            .OrderBy(item => item.Position.Track).ThenBy(item => item.Position.Staff).ThenBy(item => item.Position.Bar)
            .ThenBy(item => item.Position.Voice).ThenBy(item => item.Position.Beat).ToList();
        return selection.Takeable(score, sorted, isSelectionRange, activeTrack);
    }

    /// <summary>Selects the odd (or even) points in the mode of the switch. "" when the selection changed, else the sentence that says why not.</summary>
    public static string Run(Score score, Selection selection, int activeTrack, GridUnit unit, GridParity parity, NoteFilterTarget target)
    {
        string voiceProblem = VoiceProblem(score, selection, activeTrack, unit, parity, target);
        return voiceProblem.Length > 0 ? voiceProblem : selection.CombineByMode(score, Find(score, selection, activeTrack, unit, parity, target));
    }

    private static string VoiceProblem(Score score, Selection selection, int activeTrack, GridUnit unit, GridParity parity, NoteFilterTarget target) =>
        selection.OnlyOtherVoicesMatch(range => Find(score, range, activeTrack, unit, parity, target).Count, NounOf(target));

    private static string EveryVoiceProblem(Score score, Selection selection, int activeTrack, GridUnit unit, NoteFilterTarget target, int every, int first, int offsetTicks) =>
        selection.OnlyOtherVoicesMatch(range => FindEvery(score, range, activeTrack, unit, target, every, first, offsetTicks).Count, NounOf(target));

    private static string NounOf(NoteFilterTarget target) => target == NoteFilterTarget.Rests ? "rest" : "note";

    /// <summary>
    /// Every Nth: every <paramref name="every"/>th grid point of the selection, the first one (the first point inside the selection) included. Unlike Odd/Even the
    /// points are counted from the start of the selection, not of each bar; the grid points are numbered by time, so a held note or a rest between two notes still takes its points
    /// ("every second beat" is every second beat, whatever sits on it). The notes of a chord share one point. Only the picked kind is picked (notes or rests).
    /// With an offset, the points that start before the selection start plus <paramref name="offsetTicks"/> are left out first, and the count starts at the first point left;
    /// <paramref name="first"/> is which point of every group counts (0 = the first, 1 = the second ...).
    /// </summary>
    public static IReadOnlyList<SelectedItem> FindEvery(Score score, Selection selection, int activeTrack, GridUnit unit, NoteFilterTarget target, int every, int first = 0, int offsetTicks = 0)
    {
        var picked = new List<SelectedItem>();
        var clock = new GridClock(score, unit);
        // The first grid point at or after the offset is point 0; a range that starts between two points starts counting at the next one.
        var (rangeBar, rangePlace) = clock.Advance(RangeStart(score, selection), offsetTicks);
        long firstPoint = clock.FirstPointFrom(rangeBar, rangePlace);
        foreach (var item in PointsFrom(score, selection, activeTrack, unit, target, offsetTicks))
        {
            long point = clock.PointOf(item.Position.Bar, PlaceOf(score, item)) - firstPoint;
            if (point >= 0 && point % every == first % every)
            {
                picked.Add(item);
            }
        }

        return picked
            .OrderBy(item => item.Position.Track).ThenBy(item => item.Position.Staff).ThenBy(item => item.Position.Bar)
            .ThenBy(item => item.Position.Voice).ThenBy(item => item.Position.Beat).ToList();
    }

    /// <summary>Selects every Nth point in the mode of the switch. "" when the selection changed, else the sentence that says why not.</summary>
    public static string RunEvery(Score score, Selection selection, int activeTrack, GridUnit unit, NoteFilterTarget target, int every, int first = 0, int offsetTicks = 0)
    {
        if (every < 1)
        {
            return "Every needs a number from 1 up.";
        }

        if (IsOffsetTooLong(score, selection, activeTrack, unit, target, offsetTicks))
        {
            return OffsetTooLongSentence;
        }

        string voiceProblem = EveryVoiceProblem(score, selection, activeTrack, unit, target, every, first, offsetTicks);
        return voiceProblem.Length > 0
            ? voiceProblem
            : selection.CombineByMode(score, FindEvery(score, selection, activeTrack, unit, target, every, first, offsetTicks));
    }

    private const string OffsetTooLongSentence = "The offset is longer than the selection, so no point is left. Use a shorter offset.";

    /// <summary>Whether the offset leaves no grid point of a range that has some: the run refuses it and the preview says so.</summary>
    private static bool IsOffsetTooLong(Score score, Selection selection, int activeTrack, GridUnit unit, NoteFilterTarget target, int offsetTicks) =>
        offsetTicks > 0 && PointsFrom(score, selection, activeTrack, unit, target, offsetTicks).Count == 0
        && Points(score, selection, activeTrack, unit, target, 1, 0).Count > 0;

    /// <summary>Every grid point of the range that starts at or after the selection start plus <paramref name="offsetTicks"/> (the song start with nothing selected).</summary>
    private static List<SelectedItem> PointsFrom(Score score, Selection selection, int activeTrack, GridUnit unit, NoteFilterTarget target, int offsetTicks)
    {
        var points = Points(score, selection, activeTrack, unit, target, 1, 0);
        if (offsetTicks <= 0)
        {
            return points;
        }

        var (firstBar, firstPlace) = new GridClock(score, unit).Advance(RangeStart(score, selection), offsetTicks);
        return points.Where(item => item.Position.Bar > firstBar
            || (item.Position.Bar == firstBar && PlaceOf(score, item) >= firstPlace - GridToleranceTicks)).ToList();
    }

    // Bar and place, not the time from the song start: right after Pickup bar the first two bars still have the same start.
    private static (int Bar, double Place) RangeStart(Score score, Selection selection) =>
        selection.IsEmpty ? (0, 0) : selection.Items.Min(item => (item.Position.Bar, PlaceOf(score, item)));

    /// <summary>Where the item's beat starts in its bar, in ticks.</summary>
    private static double PlaceOf(Score score, SelectedItem item) => Selection.Find(score, item.Position) is { } beat ? TupletTime.StartInBar(beat) : 0;

    private const double GridToleranceTicks = 0.5;

    /// <summary>
    /// Numbers the grid points of the whole song, bar by bar: a point stands at the start of every bar, so each bar has a whole number of them
    /// (its length divided by its own grid, rounded up; a beat is the note of its time signature).
    /// </summary>
    private sealed class GridClock
    {
        private readonly double[] barLengths;
        private readonly int[] barGridTicks;
        private readonly long[] barFirstPoints;

        public GridClock(Score score, GridUnit unit)
        {
            int count = score.MasterBars.Count;
            barLengths = new double[count];
            barGridTicks = new int[count];
            barFirstPoints = new long[count];
            long points = 0;
            for (int index = 0; index < count; index++)
            {
                var bar = score.MasterBars[index];
                barLengths[index] = bar.CalculateDuration();
                barGridTicks[index] = TicksOf(unit, (int)bar.TimeSignatureDenominator);
                barFirstPoints[index] = points;
                points += (long)Math.Ceiling((barLengths[index] - GridToleranceTicks) / barGridTicks[index]);
            }
        }

        /// <summary>The number of the grid point at this place of the bar.</summary>
        public long PointOf(int bar, double place) => barFirstPoints[bar] + (long)Math.Round(place / barGridTicks[bar]);

        /// <summary>The number of the first grid point at or after this place of the bar.</summary>
        public long FirstPointFrom(int bar, double place) => barFirstPoints[bar] + (long)Math.Ceiling((place - GridToleranceTicks) / barGridTicks[bar]);

        /// <summary>The bar and place this many ticks later.</summary>
        public (int Bar, double Place) Advance((int Bar, double Place) start, int ticks)
        {
            var (bar, place) = start;
            place += ticks;
            while (bar + 1 < barLengths.Length && place >= barLengths[bar] - GridToleranceTicks)
            {
                place -= barLengths[bar];
                bar++;
            }

            return (bar, place);
        }
    }

    private const string EveryNthChoice = "Every Nth";
    private const string GridStepsChoice = "Grid steps";
    private const string BeatsChoice = "Beats";
    private const string EighthsChoice = "1/8";
    private const string SixteenthsChoice = "1/16";
    private const string EighthTripletsChoice = "1/8 triplet";
    private const string SixteenthTripletsChoice = "1/16 triplet";
    private const int LargestOffset = 64;

    /// <summary>The settings of the Select with offset dialog.</summary>
    public static IReadOnlyList<ToolField> OffsetFields { get; } =
    [
        ToolField.Choice("pattern", "Pick", OddChoice, OddChoice, EvenChoice, EveryNthChoice).WithKeys("odd", "even", "every-nth"),
        ToolField.Number("every", "Every", 2, 1, LargestEvery).ShownOnlyWhen("pattern", EveryNthChoice),
        ToolField.Number("offset", "Offset", 1, 0, LargestOffset),
        ToolField.Choice("offsetBy", "Offset in", GridStepsChoice, GridStepsChoice, BeatsChoice, EighthsChoice, SixteenthsChoice, EighthTripletsChoice, SixteenthTripletsChoice)
            .WithKeys("grid-steps", "beats", "eighths", "sixteenths", "eighth-triplets", "sixteenth-triplets"),
        ToolField.Choice("grid", "Grid", BeatChoice, BeatChoice, EighthChoice, SixteenthChoice, EighthTripletChoice, SixteenthTripletChoice)
            .WithKeys("beat", "eighth", "sixteenth", "eighth-triplet", "sixteenth-triplet"),
        ToolField.Choice("target", "Select", NotesChoice, NotesChoice, RestsChoice).WithKeys("notes", "rests"),
    ];

    /// <summary>The offset of the dialog in ticks: the number times the length of the chosen step, with beats and grid steps of the first bar of the range (a bar's beat is its time signature's note value).</summary>
    private static int OffsetTicksOf(Score score, Selection selection, ToolValues values)
    {
        int firstBar = selection.IsEmpty ? 0 : selection.Items.Min(item => item.Position.Bar);
        int denominator = (int)score.MasterBars[firstBar].TimeSignatureDenominator;
        int length = values.Text("offsetBy") switch
        {
            BeatsChoice => TicksOf(GridUnit.Beat, denominator),
            EighthsChoice => EighthTicks,
            SixteenthsChoice => SixteenthTicks,
            EighthTripletsChoice => EighthTripletTicks,
            SixteenthTripletsChoice => SixteenthTripletTicks,
            _ => TicksOf(UnitOf(values), denominator),
        };
        return values.Int("offset") * length;
    }

    /// <summary>The picks of the dialog: Odd = 1st, 3rd ..., Even = 2nd, 4th ..., Every Nth = 1st, then every Nth, all counted from the first point after the offset.</summary>
    private static (int Every, int First) PatternOf(ToolValues values) => values.Text("pattern") switch
    {
        EvenChoice => (2, 1),
        EveryNthChoice => (Math.Max(1, values.Int("every")), 0),
        _ => (2, 0),
    };

    /// <summary>Runs the Select with offset tool: "" when the selection changed, else the sentence that says why not.</summary>
    public static string RunOffset(EditorScreen screen, ToolValues values)
    {
        var (every, first) = PatternOf(values);
        return RunEvery(screen.Score, screen.Selection, screen.ActiveTrack, UnitOf(values), TargetOf(values), every, first, OffsetTicksOf(screen.Score, screen.Selection, values));
    }

    /// <summary>The sentence under the settings of Select with offset.</summary>
    public static string PreviewOffset(EditorScreen screen, ToolValues values)
    {
        var target = TargetOf(values);
        var (every, first) = PatternOf(values);
        int offsetTicks = OffsetTicksOf(screen.Score, screen.Selection, values);
        if (IsOffsetTooLong(screen.Score, screen.Selection, screen.ActiveTrack, UnitOf(values), target, offsetTicks))
        {
            return OffsetTooLongSentence;
        }

        string voiceProblem = EveryVoiceProblem(screen.Score, screen.Selection, screen.ActiveTrack, UnitOf(values), target, every, first, offsetTicks);
        if (voiceProblem.Length > 0)
        {
            return voiceProblem;
        }

        return CountSentence(FindEvery(screen.Score, screen.Selection, screen.ActiveTrack, UnitOf(values), target, every, first, offsetTicks).Count, target);
    }

    private const int LargestEvery = 64;

    /// <summary>The settings Ctrl+Shift+L starts Select with offset with: Pick Every Nth, Offset 0, which is every Nth point from the start of the selection.</summary>
    public static IReadOnlyList<(string Key, string Text)> EveryNthStart { get; } = [("pattern", EveryNthChoice), ("offset", "0")];

    private static string CountSentence(int count, NoteFilterTarget target)
    {
        string noun = target == NoteFilterTarget.Rests ? "rest" : "note";
        return $"{count} {noun}{(count == 1 ? " matches" : "s match")}.";
    }

    private const string BeatChoice = "Beat";
    private const string EighthChoice = "1/8";
    private const string SixteenthChoice = "1/16";
    private const string EighthTripletChoice = "1/8 triplet";
    private const string SixteenthTripletChoice = "1/16 triplet";
    private const string OddChoice = "Odd";
    private const string EvenChoice = "Even";
    private const string NotesChoice = "Notes";
    private const string RestsChoice = "Rests";

    /// <summary>The settings of the Select on Odd/Even Beats dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice("steps", "Pick", OddChoice, OddChoice, EvenChoice).WithKeys("odd", "even"),
        ToolField.Choice("grid", "Grid", BeatChoice, BeatChoice, EighthChoice, SixteenthChoice, EighthTripletChoice, SixteenthTripletChoice)
            .WithKeys("beat", "eighth", "sixteenth", "eighth-triplet", "sixteenth-triplet"),
        ToolField.Choice("target", "Select", NotesChoice, NotesChoice, RestsChoice).WithKeys("notes", "rests"),
    ];

    private static GridUnit UnitOf(ToolValues values) => values.Text("grid") switch
    {
        EighthChoice => GridUnit.Eighth,
        SixteenthChoice => GridUnit.Sixteenth,
        EighthTripletChoice => GridUnit.EighthTriplet,
        SixteenthTripletChoice => GridUnit.SixteenthTriplet,
        _ => GridUnit.Beat,
    };

    private static GridParity ParityOf(ToolValues values) => values.Text("steps") == EvenChoice ? GridParity.Even : GridParity.Odd;

    private static NoteFilterTarget TargetOf(ToolValues values) => values.Text("target") == RestsChoice ? NoteFilterTarget.Rests : NoteFilterTarget.Notes;

    /// <summary>Runs the tool with its dialog settings: "" when the selection changed, else the sentence that says why not.</summary>
    public static string RunTool(EditorScreen screen, ToolValues values) =>
        Run(screen.Score, screen.Selection, screen.ActiveTrack, UnitOf(values), ParityOf(values), TargetOf(values));

    /// <summary>The sentence under the settings: how many notes (or rests) OK would pick.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        var target = TargetOf(values);
        string voiceProblem = VoiceProblem(screen.Score, screen.Selection, screen.ActiveTrack, UnitOf(values), ParityOf(values), target);
        if (voiceProblem.Length > 0)
        {
            return voiceProblem;
        }

        int count = Find(screen.Score, screen.Selection, screen.ActiveTrack, UnitOf(values), ParityOf(values), target).Count;
        return CountSentence(count, target);
    }
}
