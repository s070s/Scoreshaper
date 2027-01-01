using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Sheets;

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
    private readonly int[] signatureStartBars;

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
        signatureStartBars = new int[signatures.Length];
        for (int index = 1; index < signatures.Length; index++)
        {
            // A signature that changes in the middle of a bar ends that bar early; the part of a bar still counts as a bar.
            long barTicks = BarTicks(signatures[index - 1]);
            long ticksBeforeChange = signatureTicks[index] - signatureTicks[index - 1];
            signatureStartBars[index] = signatureStartBars[index - 1] + (int)((ticksBeforeChange + barTicks - 1) / barTicks);
        }
    }

    /// <summary>The bar and beat that sound at a tick, both counted from 1; bars start again at every change of the time signature.</summary>
    public BarBeat BarBeatAtTick(long tick)
    {
        long safeTick = Math.Max(0, tick);
        int index = LastIndexAtOrBefore(signatureTicks, safeTick);
        var signature = signatures[index];
        long beatTicks = BeatTicksOf(signature);
        long barTicks = BarTicks(signature);
        long ticksSinceChange = safeTick - signatureTicks[index];
        int bar = signatureStartBars[index] + (int)(ticksSinceChange / barTicks) + 1;
        int beat = (int)(ticksSinceChange % barTicks / beatTicks) + 1;
        return new BarBeat(bar, beat);
    }

    /// <summary>The length of one counted beat at the tick (a dotted quarter in 6/8, 9/8 and 12/8).</summary>
    public long BeatTicksAt(long tick) => BeatTicksOf(signatures[LastIndexAtOrBefore(signatureTicks, Math.Max(0, tick))]);

    private long BeatTicksOf(MidiTimeSignature signature) =>
        Math.Max(1, MeterGrid.BeatTicks(signature.Numerator, signature.Denominator, (long)ticksPerQuarter * QuartersPerWholeNote));

    /// <summary>
    /// The length of one beat in ticks and the beats in a bar at the start of the part: what a count-in bar is made of. A short first bar
    /// (<see cref="ShortFirstBar"/>) with its own time signature is counted in as a full bar of the second one.
    /// </summary>
    public long FirstBeatTicks => UnitTicks(CountInSignature);

    public int FirstBarBeats => CountInSignature.Numerator;

    private MidiTimeSignature CountInSignature
    {
        get
        {
            if (signatures.Length < 2)
            {
                return signatures[0];
            }

            long firstBarTicks = BarTicks(signatures[0]);
            bool isOneShortBar = signatureTicks[1] == firstBarTicks && ShortFirstBar.IsShort(firstBarTicks, BarTicks(signatures[1]), ticksPerQuarter);
            return isOneShortBar ? signatures[1] : signatures[0];
        }
    }

    /// <summary>The length of one beat in ticks and the beats in a bar of the time signature in force at the tick.</summary>
    public (long BeatTicks, int Beats) MeterAt(long tick)
    {
        var signature = signatures[LastIndexAtOrBefore(signatureTicks, Math.Max(0, tick))];
        return (UnitTicks(signature), signature.Numerator);
    }

    /// <summary>The tempo in force at the tick, as MIDI writes it.</summary>
    public long MicrosecondsPerQuarterAt(long tick)
    {
        const double MicrosecondsPerSecond = 1_000_000;
        return (long)Math.Round(secondsPerTick[LastIndexAtOrBefore(startTicks, Math.Max(0, tick))] * ticksPerQuarter * MicrosecondsPerSecond);
    }

    /// <summary>The tick where a bar starts, bars counted from 1 as BarBeatAtTick counts them.</summary>
    public long TickAtBar(int bar)
    {
        int index = LastIndexAtOrBefore(signatureStartBars, Math.Max(0, bar - 1));
        long barTicks = BarTicks(signatures[index]);
        return signatureTicks[index] + ((Math.Max(0, bar - 1) - signatureStartBars[index]) * barTicks);
    }

    /// <summary>The note value of the lower number.</summary>
    private long UnitTicks(MidiTimeSignature signature) => Math.Max(1, (long)ticksPerQuarter * QuartersPerWholeNote / signature.Denominator);

    private long BarTicks(MidiTimeSignature signature) => UnitTicks(signature) * signature.Numerator;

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

    /// <summary>The length of one beat at this moment, as the Editor counts it (a quarter in 4/4, three eighths in 6/8, a half in 2/2).</summary>
    public double BeatSecondsAt(double seconds)
    {
        var signature = SignatureAt(seconds);
        return UnitSecondsAt(seconds) * (MeterGrid.IsCompound(signature.Numerator, signature.Denominator) ? 3 : 1);
    }

    /// <summary>The length of one bar at this moment: the upper number of the time signature in note values of the lower one.</summary>
    public double BarSecondsAt(double seconds) => UnitSecondsAt(seconds) * SignatureAt(seconds).Numerator;

    private double UnitSecondsAt(double seconds)
    {
        int index = LastIndexAtOrBefore(startSeconds, Math.Max(0, seconds));
        double quarterSeconds = secondsPerTick[index] * ticksPerQuarter;
        return quarterSeconds * QuartersPerWholeNote / SignatureAt(seconds).Denominator;
    }

    private MidiTimeSignature SignatureAt(double seconds) => signatures[LastIndexAtOrBefore(signatureTicks, TickAt(seconds))];

    private static int LastIndexAtOrBefore<T>(T[] sortedStarts, T value)
        where T : IComparable<T>
    {
        int found = Array.BinarySearch(sortedStarts, value);
        return found >= 0 ? found : Math.Max(0, ~found - 1);
    }
}

/// <summary>A place in the music, as a musician counts it: bar 1 beat 1 is the start.</summary>
public readonly record struct BarBeat(int Bar, int Beat);

/// <summary>A bar as it is heard: its number as written, which time through this is, whether it is played more than once, and where it starts.</summary>
public readonly record struct PlayedPlace(int Bar, int Round, bool IsPlayedAgain, long StartTick);

/// <summary>A note that sounds right now, as columns and rows of a picture of the given size (both ends included, row 0 at the top).</summary>
public readonly record struct SoundingNote(int PartIndex, int FirstColumn, int LastColumn, int TopRow, int BottomRow);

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
    private readonly long endTick;

    // Empty when the bars as written are not known: a MIDI file with no song file beside it.
    private readonly PlayedPlace[] playedPlaces;
    private readonly long[] playedStartTicks;

    // The lowest and highest pitch of each kind of notes, found once so the strip can ask which notes sound many times a second.
    private readonly PitchRange? melodicPitches;
    private readonly PitchRange? drumPitches;

    private NotePreview(MidiSong song, IReadOnlyList<PlayedMasterBar> playedBars)
    {
        playedPlaces = PlacesOf(playedBars);
        playedStartTicks = [.. playedPlaces.Select(place => place.StartTick)];
        clock = new TempoClock(song);
        foreach (var part in song.Parts)
        {
            var timed = part.Notes
                .Select(note => new TimedNote(clock.SecondsAt(note.StartTick), clock.SecondsAt(Math.Max(note.StartTick, note.EndTick)), note.Pitch))
                .ToArray();
            parts.Add(new PartNotes(part.IsDrums, timed));
            DurationSeconds = Math.Max(DurationSeconds, timed.Length == 0 ? 0 : timed.Max(note => note.End));
            endTick = Math.Max(endTick, part.Notes.Count == 0 ? 0 : part.Notes.Max(note => Math.Max(note.StartTick, note.EndTick)));
        }

        // The silent bars up to the part's end mark belong to it: they are drawn as empty space and can be marked.
        if (PartEnd.Of(song) is { } partEnd)
        {
            endTick = partEnd;
            DurationSeconds = Math.Max(DurationSeconds, clock.SecondsAt(partEnd));
        }

        melodicPitches = PitchesOf(isDrums: false);
        drumPitches = PitchesOf(isDrums: true);
    }

    /// <summary>The time of the part's end, or of the last note's end when that is later; 0 when the part has no notes.</summary>
    public double DurationSeconds { get; }

    /// <summary>One entry per part of the song (also parts without notes), so a part keeps its colour number.</summary>
    public int PartCount => parts.Count;

    public bool HasNotes => parts.Any(part => part.Notes.Length > 0);

    /// <param name="playedBars">The bars in the order they are heard, from the writer that made the MIDI data; null when not known.</param>
    public static NotePreview From(MidiSong song, IReadOnlyList<PlayedMasterBar>? playedBars = null) => new(song, playedBars ?? []);

    /// <summary>The written bar, the round and the start of the bar heard at a time; null when the bars as written are not known.</summary>
    public PlayedPlace? PlayedPlaceAt(double seconds) =>
        playedPlaces.Length == 0 ? null : playedPlaces[Math.Max(0, LastPlayedAtOrBefore(PlaceTick(seconds)))];

    /// <summary>"Bar 38, beat 1 (2nd time)": the bar as the Editor and the sheet number it; without the written bars, as the MIDI data counts them.</summary>
    public string PlaceText(double seconds)
    {
        if (PlayedPlaceAt(seconds) is not { } played)
        {
            return StripWords.Place(BarBeatAt(seconds));
        }

        long tick = PlaceTick(seconds);
        int beat = (int)(Math.Max(0, tick - played.StartTick) / clock.BeatTicksAt(tick)) + 1;
        string place = StripWords.Place(new BarBeat(played.Bar, beat));
        return played.IsPlayedAgain ? $"{place} ({StripWords.Ordinal(played.Round)} time)" : place;
    }

    private long PlaceTick(double seconds) => Math.Min(seconds > 0 ? clock.TickAt(seconds) : 0, Math.Max(0, endTick - 1));

    private int LastPlayedAtOrBefore(long tick)
    {
        int found = Array.BinarySearch(playedStartTicks, tick);
        return found >= 0 ? found : ~found - 1;
    }

    private static PlayedPlace[] PlacesOf(IReadOnlyList<PlayedMasterBar> playedBars)
    {
        var timesPlayed = playedBars.GroupBy(played => played.Bar.Index).ToDictionary(group => group.Key, group => group.Count());
        var rounds = new Dictionary<int, int>();
        var places = new List<PlayedPlace>();
        foreach (var played in playedBars)
        {
            int index = (int)played.Bar.Index;
            int round = rounds.GetValueOrDefault(index) + 1;
            rounds[index] = round;
            places.Add(new PlayedPlace(index + 1, round, timesPlayed[played.Bar.Index] > 1, (long)Math.Round(played.StartTick)));
        }

        return [.. places];
    }

    /// <summary>The length of one beat at this moment, the step of the Left and Right keys.</summary>
    public double BeatSecondsAt(double seconds) => clock.BeatSecondsAt(seconds);

    /// <summary>The length of one bar at this moment.</summary>
    public double BarSecondsAt(double seconds) => clock.BarSecondsAt(seconds);

    /// <summary>
    /// The bar and beat at a place in seconds, following the part's own tempo and time signature changes. Before the
    /// first note it is bar 1, beat 1; at and after the end it stays in the last bar.
    /// </summary>
    public BarBeat BarBeatAt(double seconds)
    {
        return clock.BarBeatAtTick(PlaceTick(seconds));
    }

    /// <summary>How many bars the part has, counted like BarBeatAt (the last bar ends at the part's end, see <see cref="PartEnd"/>).</summary>
    public int BarCount => clock.BarBeatAtTick(Math.Max(0, endTick - 1)).Bar;

    /// <summary>Where a bar starts, in seconds (bars counted from 1).</summary>
    public double BarStartSeconds(int bar) => Math.Min(clock.SecondsAt(clock.TickAtBar(bar)), DurationSeconds);

    /// <summary>Where a bar ends, in seconds: the start of the next bar, or the end of the part for the last bar.</summary>
    public double BarEndSeconds(int bar) => BarStartSeconds(bar + 1);

    /// <summary>
    /// The notes that sound at a place in seconds, placed in a picture of width x height pixels exactly as Reduce draws
    /// them. A note sounds from its start up to, not including, its end.
    /// </summary>
    public List<SoundingNote> SoundingAt(double seconds, int width, int height)
    {
        var sounding = new List<SoundingNote>();
        if (width < 1 || height < 1 || !HasNotes)
        {
            return sounding;
        }

        var melodicBand = BandFor(isDrums: false, height);
        var drumBand = BandFor(isDrums: true, height);
        for (int partIndex = 0; partIndex < parts.Count; partIndex++)
        {
            var part = parts[partIndex];
            var band = part.IsDrums ? drumBand : melodicBand;
            foreach (var note in part.Notes)
            {
                if (note.Start > seconds || seconds >= note.End)
                {
                    continue;
                }

                int firstColumn = ColumnAt(note.Start, DurationSeconds, width);
                int lastColumn = Math.Max(firstColumn, EndColumnAt(note.End, DurationSeconds, width));
                var (topRow, bottomRow) = band.RowsOf(note.Pitch);
                sounding.Add(new SoundingNote(partIndex, firstColumn, lastColumn, topRow, bottomRow));
            }
        }

        return sounding;
    }

    private PitchRange? PitchesOf(bool isDrums)
    {
        var pitches = parts.Where(part => part.IsDrums == isDrums).SelectMany(part => part.Notes).Select(note => note.Pitch).ToList();
        return pitches.Count == 0 ? null : new PitchRange(pitches.Min(), pitches.Max());
    }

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

        var range = isDrums ? drumPitches : melodicPitches;
        if (range == null)
        {
            return new Band(firstRow, rowCount, 0, MinimumSemitones);
        }

        int lowest = range.Value.Lowest;
        int usedSemitones = range.Value.Highest - lowest + 1;
        int semitones = Math.Max(MinimumSemitones, usedSemitones);
        lowest -= (semitones - usedSemitones) / 2;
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

    private readonly record struct PitchRange(int Lowest, int Highest);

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
