namespace GuitarProWizard.Core.Midi;

/// <summary>Turns MIDI ticks into seconds and back with the song's tempo changes, so a picture of the notes lines up with the sound.</summary>
public sealed class TempoClock
{
    private const double DefaultBeatsPerMinute = 120;
    private const int DefaultTicksPerQuarter = 480;
    private const double SecondsPerMinute = 60;
    private const int DefaultNumerator = 4;
    private const int DefaultDenominator = 4;
    private const int QuartersPerWholeNote = 4;

    private readonly long[] startTicks;
    private readonly double[] startSeconds;
    private readonly double[] secondsPerTick;
    private readonly int ticksPerQuarter;
    private readonly long[] signatureTicks;
    private readonly MidiTimeSignature[] signatures;

    public TempoClock(MidiSong song)
    {
        ticksPerQuarter = song.TicksPerQuarter > 0 ? song.TicksPerQuarter : DefaultTicksPerQuarter;
        var segments = new List<(long Tick, double Seconds, double PerTick)>();
        foreach (var tempo in song.Tempos.OrderBy(tempo => tempo.Tick))
        {
            double beatsPerMinute = tempo.BeatsPerMinute > 0 ? tempo.BeatsPerMinute : DefaultBeatsPerMinute;
            double perTick = SecondsPerMinute / (beatsPerMinute * ticksPerQuarter);
            long tick = Math.Max(0, tempo.Tick);
            if (segments.Count > 0 && tick == segments[^1].Tick)
            {
                segments[^1] = (tick, segments[^1].Seconds, perTick);
                continue;
            }

            double seconds = segments.Count == 0 ? 0 : segments[^1].Seconds + ((tick - segments[^1].Tick) * segments[^1].PerTick);
            segments.Add((tick, seconds, perTick));
        }

        if (segments.Count == 0 || segments[0].Tick > 0)
        {
            // Without a tempo at tick 0 MIDI plays at 120 beats per minute until the first change.
            double perTick = SecondsPerMinute / (DefaultBeatsPerMinute * ticksPerQuarter);
            segments.Insert(0, (0, 0, perTick));
            for (int index = 1; index < segments.Count; index++)
            {
                double seconds = segments[index - 1].Seconds + ((segments[index].Tick - segments[index - 1].Tick) * segments[index - 1].PerTick);
                segments[index] = (segments[index].Tick, seconds, segments[index].PerTick);
            }
        }

        startTicks = [.. segments.Select(segment => segment.Tick)];
        startSeconds = [.. segments.Select(segment => segment.Seconds)];
        secondsPerTick = [.. segments.Select(segment => segment.PerTick)];
        // Two signatures on the same tick: the later one wins, as with tempo changes above.
        var ordered = song.TimeSignatures.Where(signature => signature.Numerator > 0 && signature.Denominator > 0)
            .OrderBy(signature => signature.Tick).GroupBy(signature => signature.Tick).Select(group => group.Last()).ToList();
        if (ordered.Count == 0 || ordered[0].Tick > 0)
        {
            ordered.Insert(0, new MidiTimeSignature(0, DefaultNumerator, DefaultDenominator));
        }

        signatures = [.. ordered];
        signatureTicks = [.. ordered.Select(signature => signature.Tick)];
    }

    public double SecondsAt(long tick)
    {
        if (tick <= 0)
        {
            return 0;
        }

        int index = LastIndexAtOrBefore(startTicks, tick);
        return startSeconds[index] + ((tick - startTicks[index]) * secondsPerTick[index]);
    }

    public long TickAt(double seconds)
    {
        if (seconds <= 0)
        {
            return 0;
        }

        int index = LastIndexAtOrBefore(startSeconds, seconds);
        return startTicks[index] + (long)Math.Round((seconds - startSeconds[index]) / secondsPerTick[index]);
    }

    /// <summary>The length of one beat at this moment: the note value of the time signature's lower number (a quarter in 4/4, an eighth in 6/8, a half in 2/2).</summary>
    public double BeatSecondsAt(double seconds)
    {
        int index = LastIndexAtOrBefore(startSeconds, Math.Max(0, seconds));
        double quarterSeconds = secondsPerTick[index] * ticksPerQuarter;
        return quarterSeconds * QuartersPerWholeNote / SignatureAt(seconds).Denominator;
    }

    /// <summary>The length of one bar at this moment: the upper number of the time signature in beats.</summary>
    public double BarSecondsAt(double seconds) => BeatSecondsAt(seconds) * SignatureAt(seconds).Numerator;

    private MidiTimeSignature SignatureAt(double seconds) => signatures[LastIndexAtOrBefore(signatureTicks, TickAt(seconds))];

    private static int LastIndexAtOrBefore<T>(T[] sortedStarts, T value)
        where T : IComparable<T>
    {
        int found = Array.BinarySearch(sortedStarts, value);
        return found >= 0 ? found : Math.Max(0, ~found - 1);
    }
}

/// <summary>One run of lit pixels of a part in a picture column: rows TopRow to BottomRow, both included, row 0 at the top.</summary>
public readonly record struct PreviewBar(int PartIndex, int Column, int TopRow, int BottomRow);

/// <summary>
/// A part's notes in seconds, ready to be fitted to a picture of any size: time runs left to right over the whole
/// part, pitch from low (bottom) to high (top), drums in their own band under the other notes.
/// </summary>
public sealed class NotePreview
{
    private const int MinimumSemitones = 12;
    private const int DrumBandShare = 4;

    private readonly TempoClock clock;
    private readonly List<PartNotes> parts = [];

    private NotePreview(MidiSong song)
    {
        clock = new TempoClock(song);
        foreach (var part in song.Parts)
        {
            var timed = part.Notes
                .Select(note => new TimedNote(clock.SecondsAt(note.StartTick), clock.SecondsAt(Math.Max(note.StartTick, note.EndTick)), note.Pitch))
                .ToArray();
            parts.Add(new PartNotes(part.IsDrums, timed));
            DurationSeconds = Math.Max(DurationSeconds, timed.Length == 0 ? 0 : timed.Max(note => note.End));
        }
    }

    /// <summary>The time of the last note's end; 0 when the part has no notes.</summary>
    public double DurationSeconds { get; }

    /// <summary>One entry per part of the song (also parts without notes), so a part keeps its colour number.</summary>
    public int PartCount => parts.Count;

    public bool HasNotes => parts.Any(part => part.Notes.Length > 0);

    public static NotePreview From(MidiSong song) => new(song);

    /// <summary>The length of one beat at this moment, the step of the Left and Right keys.</summary>
    public double BeatSecondsAt(double seconds) => clock.BeatSecondsAt(seconds);

    /// <summary>The length of one bar at this moment.</summary>
    public double BarSecondsAt(double seconds) => clock.BarSecondsAt(seconds);

    /// <summary>
    /// Fits every note to a picture of width x height pixels: one pass over the notes, then the pixels of each part are
    /// merged into vertical runs per column, so any number of notes narrower than a pixel stay readable.
    /// </summary>
    public List<PreviewBar> Reduce(int width, int height)
    {
        var bars = new List<PreviewBar>();
        if (width < 1 || height < 1 || !HasNotes)
        {
            return bars;
        }

        var melodicBand = BandFor(isDrums: false, height);
        var drumBand = BandFor(isDrums: true, height);
        for (int partIndex = 0; partIndex < parts.Count; partIndex++)
        {
            var part = parts[partIndex];
            if (part.Notes.Length == 0)
            {
                continue;
            }

            var band = part.IsDrums ? drumBand : melodicBand;
            AddBars(bars, partIndex, LightPixels(part, band, width, height), width, height);
        }

        return bars;
    }

    /// <summary>Which rows of the picture a kind of notes uses and which pitches they cover (at least one octave).</summary>
    private Band BandFor(bool isDrums, int height)
    {
        bool hasDrums = parts.Any(part => part.IsDrums && part.Notes.Length > 0);
        bool hasMelodic = parts.Any(part => !part.IsDrums && part.Notes.Length > 0);
        int firstRow = 0;
        int rowCount = height;
        if (hasDrums && hasMelodic && height >= 2)
        {
            int drumRows = Math.Max(1, height / DrumBandShare);
            rowCount = isDrums ? drumRows : height - drumRows;
            firstRow = isDrums ? height - drumRows : 0;
        }

        var pitches = parts.Where(part => part.IsDrums == isDrums).SelectMany(part => part.Notes).Select(note => note.Pitch).ToList();
        if (pitches.Count == 0)
        {
            return new Band(firstRow, rowCount, 0, MinimumSemitones);
        }

        int lowest = pitches.Min();
        int semitones = Math.Max(MinimumSemitones, pitches.Max() - lowest + 1);
        lowest -= (semitones - (pitches.Max() - lowest + 1)) / 2;
        return new Band(firstRow, rowCount, lowest, semitones);
    }

    private bool[] LightPixels(PartNotes part, Band band, int width, int height)
    {
        var lit = new bool[width * height];
        double duration = DurationSeconds;
        foreach (var note in part.Notes)
        {
            int firstColumn = ColumnAt(note.Start, duration, width);
            int lastColumn = Math.Max(firstColumn, EndColumnAt(note.End, duration, width));
            var (topRow, bottomRow) = band.RowsOf(note.Pitch);
            for (int column = firstColumn; column <= lastColumn; column++)
            {
                for (int row = topRow; row <= bottomRow; row++)
                {
                    lit[(row * width) + column] = true;
                }
            }
        }

        return lit;
    }

    private static void AddBars(List<PreviewBar> bars, int partIndex, bool[] lit, int width, int height)
    {
        for (int column = 0; column < width; column++)
        {
            int runStart = -1;
            for (int row = 0; row <= height; row++)
            {
                bool isLit = row < height && lit[(row * width) + column];
                if (isLit && runStart < 0)
                {
                    runStart = row;
                }
                else if (!isLit && runStart >= 0)
                {
                    bars.Add(new PreviewBar(partIndex, column, runStart, row - 1));
                    runStart = -1;
                }
            }
        }
    }

    private static int ColumnAt(double seconds, double duration, int width) =>
        duration <= 0 ? 0 : Math.Clamp((int)Math.Floor(seconds / duration * width), 0, width - 1);

    private static int EndColumnAt(double seconds, double duration, int width) =>
        duration <= 0 ? 0 : Math.Clamp((int)Math.Ceiling(seconds / duration * width) - 1, 0, width - 1);

    private readonly record struct TimedNote(double Start, double End, int Pitch);

    private sealed record PartNotes(bool IsDrums, TimedNote[] Notes);

    private readonly record struct Band(int FirstRow, int RowCount, int LowestPitch, int Semitones)
    {
        /// <summary>The rows of one pitch: its share of the band, at least one row, the lowest pitch at the bottom.</summary>
        public (int Top, int Bottom) RowsOf(int pitch)
        {
            int cell = Math.Clamp(pitch - LowestPitch, 0, Semitones - 1);
            int fromBottomLow = cell * RowCount / Semitones;
            int fromBottomHigh = Math.Max(fromBottomLow, ((cell + 1) * RowCount / Semitones) - 1);
            int lastRow = FirstRow + RowCount - 1;
            return (lastRow - fromBottomHigh, lastRow - fromBottomLow);
        }
    }
}
