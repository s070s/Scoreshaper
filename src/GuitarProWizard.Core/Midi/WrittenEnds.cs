namespace GuitarProWizard.Core.Midi;

/// <summary>
/// A note of a MIDI file often sounds shorter than it is written (palm mute, a dead note, staccato, a program that ends each note a little
/// early), and its sounding end then leaves tiny notes and rests on the page. This gives such a chord a longer written end. Only the writing
/// changes: the note keeps its exact sounding length (<see cref="MidiNoteValues"/>).
/// </summary>
internal static class WrittenEnds
{
    private const int Eighth = BarLayout.StepsPerQuarter / 2;
    private const int ThirtySecond = BarLayout.StepsPerQuarter / 8;
    private const int SixteenthTriplet = BarLayout.StepsPerQuarter / 6;

    // A sounding length this near to a note value is a real short note with a real rest behind it.
    private const double RealValueTolerance = 0.03;

    // 64th, 32nd, dotted 32nd, 16th and dotted 16th notes.
    private static readonly int[] StraightValues =
    [
        BarLayout.StepsPerQuarter / 16, ThirtySecond, 3 * BarLayout.StepsPerQuarter / 16, BarLayout.StepsPerQuarter / 4,
        3 * BarLayout.StepsPerQuarter / 8,
    ];

    // 32nd, 16th and eighth-note triplets.
    private static readonly int[] TripletValues = [BarLayout.StepsPerQuarter / 12, SixteenthTriplet, BarLayout.StepsPerQuarter / 3];

    /// <summary>The chords of one voice of a pitched part, in order.</summary>
    public static void Lengthen(List<Chord> voice, RhythmGrid grid)
    {
        for (int index = 0; index < voice.Count; index++)
        {
            int nextStart = index + 1 < voice.Count ? voice[index + 1].Start : int.MaxValue;
            voice[index].End = EndOf(voice[index], nextStart, grid);
        }
    }

    private static int EndOf(Chord chord, int nextStart, RhythmGrid grid)
    {
        bool isShort = chord.End - chord.Start < Eighth;
        // A short chord goes by the beat it starts in, a longer one by the beat it ends in.
        var beat = grid.WindowOf(isShort ? chord.Start : chord.End - 1);
        if (beat is null || SoundsForARealValue(chord, beat, isShort, grid))
        {
            return chord.End;
        }

        return isShort ? ShortChordEnd(chord, nextStart, beat, grid) : LongChordEnd(chord, nextStart, beat, grid);
    }

    private static bool SoundsForARealValue(Chord chord, BeatWindow beat, bool isShort, RhythmGrid grid)
    {
        double sounding = grid.ToSteps(chord.Sources.Values.Max(note => note.EndTick - note.StartTick));
        var values = beat.IsTriplet ? TripletValues : StraightValues;
        return values.Any(value => IsNear(sounding, value)) || (!isShort && SoundsAsWritten(chord, sounding, grid));
    }

    // Only a length that is one note counts: a quarter held for 90% rounds to a dotted eighth tied to a 32nd, which nobody wrote.
    private static bool SoundsAsWritten(Chord chord, double sounding, RhythmGrid grid) =>
        IsNear(sounding, chord.End - chord.Start) && grid.SplitIntoNotes(chord.Start, chord.End).Count == 1;

    private static bool IsNear(double sounding, int value) => Math.Abs(sounding - value) <= value * RealValueTolerance;

    private static int ShortChordEnd(Chord chord, int nextStart, BeatWindow beat, RhythmGrid grid)
    {
        if (beat.IsTriplet)
        {
            // Never shorter: a chord that sounds on into the next beat keeps its end.
            return Math.Max(chord.End, Math.Min(nextStart, beat.End));
        }

        if (nextStart <= chord.Start + Eighth)
        {
            return nextStart;
        }

        return Math.Min(nextStart, EighthLine(chord.End, grid));
    }

    // Closes a small gap to the next chord, or to the next eighth line when no chord comes before it.
    private static int LongChordEnd(Chord chord, int nextStart, BeatWindow beat, RhythmGrid grid)
    {
        int line = beat.IsTriplet ? beat.End : EighthLine(chord.End, grid);
        int target = Math.Min(nextStart, line);
        int largestGap = beat.IsTriplet ? SixteenthTriplet : ThirtySecond;
        return target - chord.End <= largestGap ? target : chord.End;
    }

    // The first eighth line at or after an end, counted from the start of its beat so that it follows the bar lines; a short last beat
    // of a bar ends before its eighth line.
    private static int EighthLine(int end, RhythmGrid grid)
    {
        var beat = grid.WindowOf(end - 1);
        if (beat is null)
        {
            return end;
        }

        int line = beat.Start + (end - beat.Start + Eighth - 1) / Eighth * Eighth;
        return Math.Min(line, beat.End);
    }
}
