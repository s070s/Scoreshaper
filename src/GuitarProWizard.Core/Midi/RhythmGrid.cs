namespace GuitarProWizard.Core.Midi;

/// <summary>One quarter-note beat of a bar, in grid steps, and whether this track plays it in triplets.</summary>
public sealed record BeatWindow(int Start, int Length, bool IsTriplet)
{
    public int End => Start + Length;
}

/// <summary>A written note length: 1 = whole note, 4 = quarter note; Triplet = three in the time of two.</summary>
public readonly record struct NoteLength(int Value, bool Dotted, bool Triplet);

/// <summary>
/// Decides beat by beat whether a track plays straight or in triplets, then rounds note times to that beat's grid:
/// 32nd notes for straight beats, 16th-note triplets for triplet beats (this also covers swing). A beat is a triplet beat
/// only when its notes clearly fit the triplet grid better, so slightly uneven straight playing stays straight.
/// </summary>
public sealed class RhythmGrid
{
    public const int StraightStep = BarLayout.StepsPerQuarter / 8;
    public const int TripletStep = BarLayout.StepsPerQuarter / 6;

    // Triplets win only when their rounding error is at most this share of the straight error.
    private const double TripletEvidence = 0.5;

    // Straight lengths in steps, longest first (a 32nd note = 3 steps).
    private static readonly (int Steps, NoteLength Length)[] StraightLengths =
    [
        (96, new(1, false, false)), (72, new(2, true, false)), (48, new(2, false, false)), (36, new(4, true, false)),
        (24, new(4, false, false)), (18, new(8, true, false)), (12, new(8, false, false)), (9, new(16, true, false)),
        (6, new(16, false, false)), (3, new(32, false, false)),
    ];

    // Triplet lengths in steps inside one triplet beat: quarter, eighth and 16th-note triplets.
    private static readonly (int Steps, NoteLength Length)[] TripletLengths =
    [
        (16, new(4, false, true)), (8, new(8, false, true)), (4, new(16, false, true)),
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

    /// <summary>Builds the grid for one track, judging each beat by when its notes start.</summary>
    public static RhythmGrid Build(List<BarSlot> bars, MidiPart part, int ticksPerQuarter)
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
            return window with { IsTriplet = triplet };
        }).ToList();
        return new RhythmGrid(windows, ticksPerQuarter);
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

        var window = windows[index];
        int gridStep = window.IsTriplet ? TripletStep : StraightStep;
        return window.Start + (int)Math.Round((step - window.Start) / gridStep) * gridStep;
    }

    /// <summary>The next grid point after a grid point: the shortest note that can start there.</summary>
    public int NextStep(int step)
    {
        int index = WindowIndexAt(step);
        bool triplet = index >= 0 && windows[index].IsTriplet;
        return step + (triplet ? TripletStep : StraightStep);
    }

    /// <summary>The grid point before a grid point; below 0 for the first one.</summary>
    public int PreviousStep(int step)
    {
        int index = WindowIndexAt(step - 1);
        bool triplet = index >= 0 && windows[index].IsTriplet;
        return step - (triplet ? TripletStep : StraightStep);
    }

    /// <summary>
    /// Written lengths for the time from start to end (both on the grid), in order. Straight beats in a row are written
    /// together (a half note stays a half note); a triplet beat is written on its own, so every triplet group is complete.
    /// </summary>
    public List<NoteLength> SplitIntoNotes(int start, int end)
    {
        var lengths = new List<NoteLength>();
        int position = start;
        while (position < end)
        {
            int index = WindowIndexAt(position);
            if (index < 0 || !windows[index].IsTriplet)
            {
                int straightEnd = StraightRunEnd(index, end);
                AddLengths(lengths, StraightLengths, straightEnd - position);
                position = straightEnd;
                continue;
            }

            var window = windows[index];
            int pieceEnd = Math.Min(end, window.End);
            bool wholeBeat = position == window.Start && pieceEnd == window.End;
            AddLengths(lengths, wholeBeat ? StraightLengths : TripletLengths, pieceEnd - position);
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
                windows.Add(new BeatWindow(start, Math.Min(BarLayout.StepsPerQuarter, bar.End - start), IsTriplet: false));
            }
        }

        return windows;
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

    /// <summary>Where a row of straight beats starting at window index ends: at the next triplet beat or at end.</summary>
    private int StraightRunEnd(int index, int end)
    {
        if (index < 0)
        {
            return end;
        }

        for (int next = index + 1; next < windows.Count && windows[next].Start < end; next++)
        {
            if (windows[next].IsTriplet)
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
