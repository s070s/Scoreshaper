using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Midi;

namespace GuitarProWizard.AudioAddon;

/// <summary>
/// Turns the notes found for Chords and Piano into chords: notes that start within one beat position of each other (the finest step of the
/// rhythm grid, a 32nd note) start together, at the middle of their starts, so the song gets one chord instead of notes that are a hair apart.
/// A repeated note that only carries a sustained note on is one long note, a note shorter than the single-note minimum is dropped, a chord has
/// each pitch once, and a piano chord has at most <see cref="MostPianoNotes"/> notes. A guitar chord is written in one voice, so its notes end
/// together (the middle end, and never after the next chord starts). Piano notes do so only when they end close together, so a held bass keeps
/// its own end; any note ends when the same pitch is struck again, so a song has no overlapping copies of one note. A guitar chord has at most six notes too, but its six strings enforce that: the song
/// builder's planner leaves a seventh note out and tells (cutting to six here lost true notes: full clean chords went from 94 to 91 % recall).
/// A note stays unsure if any part of it was; nothing is guessed about pitch.
/// </summary>
public static class ChordGrouper
{
    /// <summary>Ten fingers, so a piano chord has at most ten notes.</summary>
    public const int MostPianoNotes = 10;

    /// <summary>
    /// No step is longer than this, however slow the tempo found: a strum is under 80 ms across, and a step of 150 ms (the beat tracker finds
    /// half the tempo of chord music) took in repeated notes after the chord, which pulled its middle start 50 ms off (distorted chords: 3 % right).
    /// </summary>
    public const double LongestStrumSeconds = 0.08;

    /// <summary>The step used when the job found no tempo: the same 50 ms the scoring and the cross-check allow between two starts.</summary>
    public const double WindowWithoutTempoSeconds = 0.05;

    /// <summary>The length of a sustained note when the job found no tempo: one beat at 120 BPM.</summary>
    public const double SustainedWithoutTempoSeconds = 0.5;

    private const int QuartersPerWholeNote = 4;

    /// <summary>The tempo in quarter notes a minute: in 6/8 the beats counted are eighth notes, half as long (0 stays 0: no tempo found).</summary>
    public static double QuartersPerMinute(double beatsPerMinute, int timeSignatureUnit) => beatsPerMinute * QuartersPerWholeNote / timeSignatureUnit;

    /// <summary>One beat position in seconds: the finest step of the rhythm grid at the tempo, at most <see cref="LongestStrumSeconds"/> (0 or less: no tempo found).</summary>
    public static double WindowSeconds(double quartersPerMinute)
    {
        if (quartersPerMinute <= 0)
        {
            return WindowWithoutTempoSeconds;
        }

        double secondsPerQuarter = 60 / quartersPerMinute;
        return Math.Min(LongestStrumSeconds, secondsPerQuarter * RhythmGrid.StraightStep / BarLayout.StepsPerQuarter);
    }

    /// <summary>The most notes one chord of this kind keeps here (a guitar chord is limited by the planner, see the class summary).</summary>
    public static int MostNotes(AudioKind kind) => kind == AudioKind.Piano ? MostPianoNotes : int.MaxValue;

    /// <summary>The chords of the found notes, as notes in order of start and pitch.</summary>
    public static IReadOnlyList<FoundNote> Group(IReadOnlyList<FoundNote> notes, AudioKind kind, double quartersPerMinute)
    {
        ArgumentNullException.ThrowIfNull(notes);

        double window = WindowSeconds(quartersPerMinute);
        double sustainedSeconds = quartersPerMinute <= 0 ? SustainedWithoutTempoSeconds : 60 / quartersPerMinute;
        List<FoundNote> merged = MergeRepeatedNotes(notes, window, sustainedSeconds);
        List<FoundNote> longEnough = merged.Where(note => note.EndSeconds - note.StartSeconds >= NoteCutter.MinNoteSeconds).ToList();
        List<List<FoundNote>> chords = StartTogether(longEnough, window, MostNotes(kind));
        if (kind == AudioKind.Chords)
        {
            EndTogether(chords);
        }
        else if (kind == AudioKind.Piano)
        {
            // Close means within half a beat.
            EndCloseNotesTogether(chords, sustainedSeconds / 2);
        }

        return EndAtNextStrike(chords.SelectMany(chord => chord).ToList());
    }

    // Per pitch, a note that follows the previous one closely and only carries it on joins it.
    private static List<FoundNote> MergeRepeatedNotes(IReadOnlyList<FoundNote> notes, double window, double sustainedSeconds)
    {
        var merged = new List<FoundNote>();
        foreach (IGrouping<int, FoundNote> samePitch in notes.GroupBy(note => note.Pitch))
        {
            FoundNote? current = null;
            foreach (FoundNote note in samePitch.OrderBy(note => note.StartSeconds))
            {
                if (current is not null && CarriesOn(current, note, notes, window, sustainedSeconds))
                {
                    current = Join(current, note);
                    continue;
                }

                if (current is not null)
                {
                    merged.Add(current);
                }

                current = note;
            }

            if (current is not null)
            {
                merged.Add(current);
            }
        }

        return merged;
    }

    // A repeated note only carries a sustained note on when it follows with no gap larger than one step, the first part was long (a quick
    // repeated note is a played note), the second way does not confirm it as a new start, and no other note starts with it (a chord that is
    // struck again starts all its notes together). Measured: joining any repeated note lost real notes of shared pitches between chords.
    private static bool CarriesOn(FoundNote first, FoundNote second, IReadOnlyList<FoundNote> allNotes, double window, double sustainedSeconds)
    {
        bool followsFirst = second.StartSeconds - first.EndSeconds <= window;
        bool firstIsSustained = first.EndSeconds - first.StartSeconds >= sustainedSeconds;
        bool startsAlone = !allNotes.Any(other => other.Pitch != second.Pitch && Math.Abs(other.StartSeconds - second.StartSeconds) <= window);
        return followsFirst && firstIsSustained && !second.Sure && startsAlone;
    }

    // The joined note is unsure when either was, and it was heard as what the first unsure one was heard as.
    private static FoundNote Join(FoundNote first, FoundNote second)
    {
        FoundNote? firstUnsure = !first.Sure ? first : !second.Sure ? second : null;
        return new FoundNote(
            first.Pitch,
            first.StartSeconds,
            Math.Max(first.EndSeconds, second.EndSeconds),
            Sure: firstUnsure is null,
            HeardAsPitch: firstUnsure?.HeardAsPitch ?? first.Pitch,
            AfterBend: first.AfterBend || second.AfterBend,
            Velocity: Math.Max(first.Velocity, second.Velocity));
    }

    // A chord is the first note not yet in a chord and every note that starts within one step of it. Its notes start at the middle of
    // their starts: the first note's start would put the last string of a slow strum more than 50 ms from where it was played.
    private static List<List<FoundNote>> StartTogether(List<FoundNote> notes, double window, int mostNotes)
    {
        List<FoundNote> ordered = notes.OrderBy(note => note.StartSeconds).ThenBy(note => note.Pitch).ToList();
        var result = new List<List<FoundNote>>();
        int index = 0;
        while (index < ordered.Count)
        {
            double firstStart = ordered[index].StartSeconds;
            var chord = new List<FoundNote>();
            while (index < ordered.Count && ordered[index].StartSeconds - firstStart <= window)
            {
                chord.Add(ordered[index]);
                index++;
            }

            // Two notes of one pitch in a chord are one struck note heard twice.
            List<FoundNote> onePerPitch = chord.GroupBy(note => note.Pitch).Select(samePitch => samePitch.Aggregate(Join)).ToList();
            List<FoundNote> kept = KeepMost(onePerPitch, mostNotes).ToList();
            double chordStart = kept.Average(note => note.StartSeconds);
            // A note that ended before the middle start is still a note of the chord: it lasts the shortest note length.
            result.Add(kept
                .Select(note => note with { StartSeconds = chordStart, EndSeconds = Math.Max(note.EndSeconds, chordStart + NoteCutter.MinNoteSeconds) })
                .OrderBy(note => note.Pitch)
                .ToList());
        }

        return result;
    }

    // One voice: the notes of a chord end at the middle of their ends (the models' ends differ by chance), but not after the next chord starts.
    private static void EndTogether(List<List<FoundNote>> chords)
    {
        for (int index = 0; index < chords.Count; index++)
        {
            double start = chords[index][0].StartSeconds;
            double end = MiddleEnd(chords[index]);
            if (index + 1 < chords.Count)
            {
                end = Math.Min(end, chords[index + 1][0].StartSeconds);
            }

            end = Math.Max(end, start + NoteCutter.MinNoteSeconds);
            chords[index] = chords[index].Select(note => note with { EndSeconds = end }).ToList();
        }
    }

    // Piano: only the ends close to the middle end become that end. A note that then runs a little into the next chord ends where it
    // starts, else the next chord would open a second voice; one that runs further is held and keeps its end.
    private static void EndCloseNotesTogether(List<List<FoundNote>> chords, double closeSeconds)
    {
        for (int index = 0; index < chords.Count; index++)
        {
            double middle = MiddleEnd(chords[index]);
            var ends = chords[index].Select(note => Math.Abs(note.EndSeconds - middle) <= closeSeconds ? note with { EndSeconds = middle } : note);
            if (index + 1 < chords.Count)
            {
                double nextStart = chords[index + 1][0].StartSeconds;
                ends = ends.Select(note => EndAtNextChord(note, nextStart, closeSeconds));
            }

            chords[index] = ends.ToList();
        }
    }

    private static double MiddleEnd(List<FoundNote> chord) => chord.Select(note => note.EndSeconds).Order().ElementAt(chord.Count / 2);

    private static FoundNote EndAtNextChord(FoundNote note, double nextStart, double closeSeconds)
    {
        double overlap = note.EndSeconds - nextStart;
        return overlap > 0 && overlap <= closeSeconds
            ? note with { EndSeconds = Math.Max(nextStart, note.StartSeconds + NoteCutter.MinNoteSeconds) }
            : note;
    }

    // A note is over when the same pitch is struck again (the model's note often rings on into the next one).
    private static List<FoundNote> EndAtNextStrike(List<FoundNote> notes)
    {
        var result = new List<FoundNote>();
        foreach (IGrouping<int, FoundNote> samePitch in notes.GroupBy(note => note.Pitch))
        {
            List<FoundNote> inOrder = samePitch.OrderBy(note => note.StartSeconds).ToList();
            for (int index = 0; index < inOrder.Count; index++)
            {
                bool hasNext = index + 1 < inOrder.Count && inOrder[index + 1].StartSeconds > inOrder[index].StartSeconds;
                double end = hasNext ? Math.Min(inOrder[index].EndSeconds, inOrder[index + 1].StartSeconds) : inOrder[index].EndSeconds;
                result.Add(inOrder[index] with { EndSeconds = Math.Max(end, inOrder[index].StartSeconds + NoteCutter.MinNoteSeconds) });
            }
        }

        return result.OrderBy(note => note.StartSeconds).ThenBy(note => note.Pitch).ToList();
    }

    // Over the limit, the notes the cross-check confirmed stay first, then the longest ones.
    private static IEnumerable<FoundNote> KeepMost(List<FoundNote> chord, int mostNotes) =>
        chord.Count <= mostNotes
            ? chord
            : chord.OrderByDescending(note => note.Sure).ThenByDescending(note => note.EndSeconds - note.StartSeconds).Take(mostNotes);
}
