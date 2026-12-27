namespace GuitarProWizard.Core.Midi;

/// <summary>
/// One quarter-note beat of a bar, in grid steps: whether this track writes it in triplets, and the grid step its notes are rounded to.
/// </summary>
public sealed record BeatWindow(int Start, int Length, bool IsTriplet, int Step)
{
    public int End => Start + Length;

    /// <summary>The steps written on their own in a beat that is not plain, so that every triplet group in them is complete.</summary>
    public int Span { get; init; } = Length;

    /// <summary>A straight beat on the 32nd or 16th grid, which is written together with the plain beats beside it.</summary>
    public bool IsPlain => !IsTriplet && Step >= RhythmGrid.StraightStep;
}

/// <summary>A written note length: 1 = whole note, 4 = quarter note; Triplet = three in the time of two.</summary>
public readonly record struct NoteLength(int Value, bool Dotted, bool Triplet);

/// <summary>
/// Decides beat by beat whether a track plays straight or in triplets, then rounds note times to that beat's grid:
/// 32nd notes for straight beats, 16th-note triplets for triplet beats (this also covers swing). A beat is a triplet beat
/// only when its notes clearly fit the triplet grid better, so slightly uneven straight playing stays straight. Where notes that
/// start clearly apart would still fall on one place, that beat alone can get 64th notes or 32nd-note triplets. A recording of
/// single notes gets 16th places in the straight beats whose times allow it (<see cref="WithSixteenthBeats"/>).
/// </summary>
public sealed class RhythmGrid
{
    public const int StraightStep = BarLayout.StepsPerQuarter / 8;
    public const int TripletStep = BarLayout.StepsPerQuarter / 6;

    // The finer grids of a crowded beat: 64th notes and 32nd-note triplets.
    private const int FinerStraightStep = BarLayout.StepsPerQuarter / 16;
    private const int FinerTripletStep = BarLayout.StepsPerQuarter / 12;
    private const int HalfBeat = BarLayout.StepsPerQuarter / 2;

    // The grid of a recording's plain playing, and how far from a 16th place a start may be heard and still belong to it.
    private const int SixteenthStep = BarLayout.StepsPerQuarter / 4;
    private const double MostSixteenthErrorSeconds = 0.045;

    // A finer grid is taken only when every note lies this near to it (in steps): nine evenly spread notes, for example, do not.
    private const double MostFinerError = 1 + 1e-9;

    // Triplets win only when their rounding error is at most this share of the straight error.
    private const double TripletEvidence = 0.5;

    // Straight lengths in steps, longest first (a 32nd note = 6 steps).
    private static readonly (int Steps, NoteLength Length)[] StraightLengths =
    [
        (192, new(1, false, false)), (144, new(2, true, false)), (96, new(2, false, false)), (72, new(4, true, false)),
        (48, new(4, false, false)), (36, new(8, true, false)), (24, new(8, false, false)), (18, new(16, true, false)),
        (12, new(16, false, false)), (9, new(32, true, false)), (6, new(32, false, false)), (3, new(64, false, false)),
    ];

    // Triplet lengths in steps inside one triplet beat: quarter, eighth, 16th and 32nd-note triplets.
    private static readonly (int Steps, NoteLength Length)[] TripletLengths =
    [
        (32, new(4, false, true)), (16, new(8, false, true)), (8, new(16, false, true)), (4, new(32, false, true)),
    ];

    private readonly List<BeatWindow> windows;
    private readonly int[] windowStarts;
    private readonly double stepsPerTick;

    private RhythmGrid(List<BeatWindow> windows, int ticksPerQuarter)
    {
        this.windows = windows;
        windowStarts = windows.Select(window => window.Start).ToArray();
        stepsPerTick = BarLayout.StepsPerQuarter / (double)ticksPerQuarter;
    }

    public IReadOnlyList<BeatWindow> Windows => windows;

    /// <summary>
    /// Builds the grid for one track, judging each beat by when its notes start. <paramref name="isClearlyApart"/> tells whether two
    /// note starts (in MIDI ticks) are too far apart to be meant as one chord; without it no beat gets a finer grid.
    /// </summary>
    public static RhythmGrid Build(List<BarSlot> bars, MidiPart part, int ticksPerQuarter, Func<long, long, bool>? isClearlyApart = null)
    {
        var straightWindows = BeatWindows(bars);
        var straightGrid = new RhythmGrid(straightWindows, ticksPerQuarter);
        var straightError = new double[straightWindows.Count];
        var tripletError = new double[straightWindows.Count];
        // Only note starts count: note ends are often cut short on purpose (staccato, palm mute) and say little.
        foreach (long tick in part.Notes.Select(note => note.StartTick))
        {
            double step = tick * straightGrid.stepsPerTick;
            int index = straightGrid.WindowIndexAt(step);
            if (index < 0)
            {
                continue;
            }

            double offset = step - straightWindows[index].Start;
            straightError[index] += DistanceToGrid(offset, StraightStep);
            tripletError[index] += DistanceToGrid(offset, TripletStep);
        }

        var windows = straightWindows.Select((window, index) =>
        {
            // Only a full beat can hold a triplet group; part beats (in 7/8, for example) stay straight.
            bool fullBeat = window.Length == BarLayout.StepsPerQuarter;
            bool triplet = fullBeat && tripletError[index] < straightError[index] * TripletEvidence;
            return window with { IsTriplet = triplet, Step = triplet ? TripletStep : StraightStep };
        }).ToList();
        var grid = new RhythmGrid(windows, ticksPerQuarter);
        return isClearlyApart is null ? grid : grid.WithFinerBeats(part.Notes, ticksPerQuarter, isClearlyApart);
    }

    /// <summary>
    /// The grid of a recording of single notes: a straight beat is rounded to 16th notes when every start in it was heard near a
    /// 16th place and no two starts, the next beat's first one included, share one. The other beats stay as they are: a start heard
    /// clearly on a 32nd place keeps it.
    /// </summary>
    public RhythmGrid WithSixteenthBeats(List<MidiNote> notes, int ticksPerQuarter, Func<long, double> secondsPerQuarterAt)
    {
        var startsByBeat = notes.Select(note => note.StartTick).Order().ToLookup(tick => WindowIndexAt(tick * stepsPerTick));
        var coarser = windows.Select((window, index) =>
            HoldsSixteenths(window, startsByBeat[index].ToList(), startsByBeat[index + 1].Take(1), secondsPerQuarterAt)
                ? window with { Step = SixteenthStep }
                : window);
        return new RhythmGrid(coarser.ToList(), ticksPerQuarter);
    }

    private bool HoldsSixteenths(BeatWindow window, List<long> starts, IEnumerable<long> nextStart, Func<long, double> secondsPerQuarterAt)
    {
        if (window.IsTriplet || window.Length % SixteenthStep != 0)
        {
            return false;
        }

        bool allNear = starts.TrueForAll(tick =>
        {
            double steps = DistanceToGrid(tick * stepsPerTick - window.Start, SixteenthStep);
            return steps / BarLayout.StepsPerQuarter * secondsPerQuarterAt(tick) <= MostSixteenthErrorSeconds;
        });
        var sixteenths = window with { Step = SixteenthStep };
        var places = starts.Concat(nextStart).Select(tick => SnapIn(sixteenths, tick * stepsPerTick)).ToList();
        return allNear && places.Distinct().Count() == places.Count;
    }

    /// <summary>A length in MIDI ticks as grid steps, not rounded.</summary>
    public double ToSteps(long ticks) => ticks * stepsPerTick;

    /// <summary>The beat that holds a step; null outside the song.</summary>
    public BeatWindow? WindowOf(int step)
    {
        int index = WindowIndexAt(step);
        return index < 0 ? null : windows[index];
    }

    /// <summary>The grid step nearest to a MIDI time.</summary>
    public int ToStep(long tick) => Snap(tick * stepsPerTick);

    /// <summary>Rounds a position (in steps) to the grid of the beat it falls in.</summary>
    public int Snap(double step)
    {
        int index = WindowIndexAt(step);
        if (index < 0)
        {
            return (int)Math.Round(step / StraightStep) * StraightStep;
        }

        return SnapIn(windows[index], step);
    }

    /// <summary>The next grid point after a grid point: the shortest note that can start there.</summary>
    public int NextStep(int step)
    {
        return step + StepAt(step);
    }

    /// <summary>The grid point before a grid point; below 0 for the first one.</summary>
    public int PreviousStep(int step)
    {
        return step - StepAt(step - 1);
    }

    /// <summary>
    /// Written lengths for the time from start to end (both on the grid), in order. Straight beats in a row are written
    /// together (a half note stays a half note); a triplet beat or a finer beat is written on its own, so every triplet group is complete.
    /// </summary>
    public List<NoteLength> SplitIntoNotes(int start, int end)
    {
        var lengths = new List<NoteLength>();
        int position = start;
        while (position < end)
        {
            int index = WindowIndexAt(position);
            if (index < 0 || windows[index].IsPlain)
            {
                int straightEnd = StraightRunEnd(index, end);
                AddLengths(lengths, StraightLengths, straightEnd - position);
                position = straightEnd;
                continue;
            }

            var window = windows[index];
            int spanStart = window.Start + (position - window.Start) / window.Span * window.Span;
            int pieceEnd = Math.Min(end, spanStart + window.Span);
            bool isWholeSpan = position == spanStart && pieceEnd == spanStart + window.Span;
            AddLengths(lengths, isWholeSpan || !window.IsTriplet ? StraightLengths : TripletLengths, pieceEnd - position);
            position = pieceEnd;
        }

        return lengths;
    }

    private static List<BeatWindow> BeatWindows(List<BarSlot> bars)
    {
        var windows = new List<BeatWindow>();
        foreach (var bar in bars)
        {
            for (int start = bar.Start; start < bar.End; start += BarLayout.StepsPerQuarter)
            {
                windows.Add(new BeatWindow(start, Math.Min(BarLayout.StepsPerQuarter, bar.End - start), IsTriplet: false, StraightStep));
            }
        }

        return windows;
    }

    private static int SnapIn(BeatWindow window, double step) =>
        window.Start + (int)Math.Round((step - window.Start) / window.Step) * window.Step;

    private int StepAt(int step)
    {
        int index = WindowIndexAt(step);
        return index < 0 ? StraightStep : windows[index].Step;
    }

    // Only crowded beats change, so uneven playing and strummed chords elsewhere stay as they are.
    private RhythmGrid WithFinerBeats(List<MidiNote> notes, int ticksPerQuarter, Func<long, long, bool> isClearlyApart)
    {
        var crowdedBeats = CrowdedBeats(notes, isClearlyApart);
        if (crowdedBeats.Count == 0)
        {
            return this;
        }

        var notesByBeat = notes.ToLookup(note => WindowIndexAt(note.StartTick * stepsPerTick));
        var finer = windows.Select((window, index) => crowdedBeats.Contains(index) ? Finer(window, notesByBeat[index], isClearlyApart) : window);
        return new RhythmGrid(finer.ToList(), ticksPerQuarter);
    }

    /// <summary>The beats of notes that are rounded onto one place although they were clearly played one after the other.</summary>
    private HashSet<int> CrowdedBeats(List<MidiNote> notes, Func<long, long, bool> isClearlyApart) =>
        notes.GroupBy(note => ToStep(note.StartTick))
            .Where(place => HasNotesInARow(place, isClearlyApart))
            .SelectMany(place => place.Where(note => note.StartTick * stepsPerTick != place.Key))
            .Select(note => WindowIndexAt(note.StartTick * stepsPerTick))
            .Where(index => index >= 0)
            .ToHashSet();

    private static bool HasNotesInARow(IEnumerable<MidiNote> place, Func<long, long, bool> isClearlyApart)
    {
        // Two of one pitch never make a chord nobody played (a flam, a drum roll): the left-out warning is theirs.
        var notes = place.DistinctBy(note => note.Pitch).OrderBy(note => note.StartTick).ToList();
        if (notes.Count < 2 || !isClearlyApart(notes[0].StartTick, notes[^1].StartTick))
        {
            return false;
        }

        return notes.Exists(later => notes.Exists(earlier => !AreHeldTogether(earlier, later) && isClearlyApart(earlier.StartTick, later.StartTick)));
    }

    // Notes that sound together for longer than they start apart are a chord played loosely, not a run.
    private static bool AreHeldTogether(MidiNote earlier, MidiNote later) =>
        Math.Min(earlier.EndTick, later.EndTick) - later.StartTick > later.StartTick - earlier.StartTick;

    /// <summary>The beat on the finer grid that holds its notes best, or as it is when no finer grid holds them.</summary>
    private BeatWindow Finer(BeatWindow window, IEnumerable<MidiNote> notes, Func<long, long, bool> isClearlyApart)
    {
        var ordered = notes.OrderBy(note => note.StartTick).ToList();
        var best = window;
        double bestError = double.MaxValue;
        foreach (var candidate in FinerWindows(window))
        {
            double? error = ErrorOn(candidate, ordered, isClearlyApart);
            if (error < bestError)
            {
                best = candidate;
                bestError = error.Value;
            }
        }

        return best;
    }

    private static IEnumerable<BeatWindow> FinerWindows(BeatWindow window)
    {
        if (!window.IsTriplet)
        {
            yield return window with { Step = FinerStraightStep };
        }

        // Three 32nd-note triplets fill a 16th, so half a beat (in 7/8, for example) can hold them too. In a straight beat each half
        // is written on its own, so an eighth beside them stays an eighth.
        if (window.Length % HalfBeat == 0)
        {
            int span = window.IsTriplet ? window.Length : HalfBeat;
            yield return window with { IsTriplet = true, Step = FinerTripletStep, Span = span };
        }
    }

    /// <summary>
    /// How far the notes lie from this grid, or null when it does not hold them: a note is off it, two that start clearly apart still
    /// share a place, or a strummed chord would come apart.
    /// </summary>
    private double? ErrorOn(BeatWindow window, List<MidiNote> ordered, Func<long, long, bool> isClearlyApart)
    {
        double total = 0;
        MidiNote? struck = null;
        var pitchAt = new Dictionary<int, int>();
        foreach (var note in ordered)
        {
            double step = note.StartTick * stepsPerTick;
            // A note this close to the one struck before it belongs to its chord.
            if (struck is not null && !isClearlyApart(struck.StartTick, note.StartTick))
            {
                double struckStep = struck.StartTick * stepsPerTick;
                if (Snap(step) == Snap(struckStep) && SnapIn(window, step) != SnapIn(window, struckStep))
                {
                    return null;
                }

                continue;
            }

            struck = note;
            double distance = DistanceToGrid(step - window.Start, window.Step);
            int place = SnapIn(window, step);
            if (distance > MostFinerError || (!pitchAt.TryAdd(place, note.Pitch) && pitchAt[place] != note.Pitch))
            {
                return null;
            }

            total += distance;
        }

        return total;
    }

    private static double DistanceToGrid(double offset, int gridStep) =>
        Math.Abs(offset - Math.Round(offset / gridStep) * gridStep);

    /// <summary>Index of the beat holding this position, or -1 outside the song.</summary>
    private int WindowIndexAt(double step)
    {
        if (windows.Count == 0 || step < 0 || step >= windows[^1].End)
        {
            return -1;
        }

        int index = Array.BinarySearch(windowStarts, (int)Math.Floor(step));
        return index >= 0 ? index : ~index - 1;
    }

    /// <summary>Where a row of plain beats starting at window index ends: at the next beat written on its own or at end.</summary>
    private int StraightRunEnd(int index, int end)
    {
        if (index < 0)
        {
            return end;
        }

        for (int next = index + 1; next < windows.Count && windows[next].Start < end; next++)
        {
            if (!windows[next].IsPlain)
            {
                return windows[next].Start;
            }
        }

        return end;
    }

    private static void AddLengths(List<NoteLength> lengths, (int Steps, NoteLength Length)[] choices, int steps)
    {
        int left = steps;
        foreach (var choice in choices)
        {
            while (left >= choice.Steps)
            {
                lengths.Add(choice.Length);
                left -= choice.Steps;
            }
        }

        if (left != 0)
        {
            // Every time on the grid fits these lengths exactly; anything else would shift all later notes.
            throw new InvalidDataException($"MIDI rhythm could not be written ({steps} grid steps).");
        }
    }
}
